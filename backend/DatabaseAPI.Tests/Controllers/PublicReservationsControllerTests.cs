using DatabaseAPI.APIModels;
using DatabaseAPI.Controllers;
using DatabaseAPI.Data;
using DatabaseAPI.DatabaseModels;
using DatabaseAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DatabaseAPI.Tests.Controllers;

public class PublicReservationsControllerTests : IDisposable
{
    private readonly DatabaseContext _context;
    private readonly PublicReservationsController _controller;

    public PublicReservationsControllerTests()
    {
        var options = new DbContextOptionsBuilder<DatabaseContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new DatabaseContext(options);
        _controller = new PublicReservationsController(
            _context,
            new ReservationSlotBookingService(_context, new PersonMatchingService(_context)),
            NullLogger<PublicReservationsController>.Instance);
    }

    public void Dispose()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    private int SeedHospital(bool active = true)
    {
        var hospital = new Hospital { Name = "Demo", Active = active, CountryScopeId = 203 };
        _context.Hospitals.Add(hospital);
        _context.SaveChanges();
        return hospital.Id;
    }

    private int SeedType(string en, string? cs = null)
    {
        var type = new ExaminationType { NameTranslation = new Translation { EN = en, CS = cs } };
        _context.ExaminationTypes.Add(type);
        _context.SaveChanges();
        return type.Id;
    }

    private void LinkType(int hospitalId, int typeId)
    {
        _context.HospitalExaminationTypes.Add(new HospitalExaminationType
        {
            HospitalId = hospitalId,
            ExaminationTypeId = typeId
        });
        _context.SaveChanges();
    }

    private ReservationSlot SeedSlot(int hospitalId, DateTime start, SlotStatus status = SlotStatus.Available)
    {
        var slot = new ReservationSlot
        {
            HospitalId = hospitalId,
            StartDateTime = start,
            EndDateTime = start.AddMinutes(30),
            Status = status,
            CountryCode = "CZ"
        };
        _context.ReservationSlots.Add(slot);
        _context.SaveChanges();
        return slot;
    }

    private static PublicBookingRequest BookingRequest(int typeId) => new()
    {
        ExaminationTypeId = typeId,
        FirstName = "Jan",
        LastName = "Novak",
        Email = "jan@example.com",
        PhoneNumber = "+420777000000"
    };

    [Fact]
    public async Task GetHospitals_ReturnsOnlyActive()
    {
        SeedHospital();
        SeedHospital(active: false);

        var result = await _controller.GetHospitals();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Single(Assert.IsType<List<PublicHospitalDto>>(ok.Value));
    }

    [Fact]
    public async Task GetExaminationTypes_FallsBackToAllWhenHospitalHasNoConfiguredTypes()
    {
        var hospitalId = SeedHospital();
        SeedType("Consultation", "Konzultace");
        SeedType("Ultrasound", "Ultrazvuk");

        var result = await _controller.GetExaminationTypes(hospitalId, "cs");

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var types = Assert.IsType<List<PublicExaminationTypeDto>>(ok.Value);
        Assert.Equal(2, types.Count);
        Assert.Contains(types, type => type.Name == "Konzultace");
    }

    [Fact]
    public async Task GetExaminationTypes_PrefersHospitalConfiguredList()
    {
        var hospitalId = SeedHospital();
        var configured = SeedType("Consultation");
        SeedType("Ultrasound");
        LinkType(hospitalId, configured);

        var result = await _controller.GetExaminationTypes(hospitalId, "en");

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var type = Assert.Single(Assert.IsType<List<PublicExaminationTypeDto>>(ok.Value));
        Assert.Equal(configured, type.Id);
    }

    [Fact]
    public async Task GetSlots_ReturnsOnlyAvailableFutureSlots()
    {
        var hospitalId = SeedHospital();
        var future = SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));
        SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1).AddHours(2), SlotStatus.Blocked);
        SeedSlot(hospitalId, DateTime.UtcNow.AddDays(-1));

        var result = await _controller.GetSlots(hospitalId, null, null, "en");

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var slot = Assert.Single(Assert.IsType<List<PublicReservationSlotDto>>(ok.Value));
        Assert.Equal(future.Id, slot.Id);
    }

    [Fact]
    public async Task GetSlots_FillsHospitalTypesWhenSlotIsUnrestricted()
    {
        var hospitalId = SeedHospital();
        var type = SeedType("Consultation");
        LinkType(hospitalId, type);
        SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));

        var result = await _controller.GetSlots(hospitalId, null, null, "en");

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var slot = Assert.Single(Assert.IsType<List<PublicReservationSlotDto>>(ok.Value));
        Assert.True(slot.AllowsAnyExaminationType);
        Assert.Equal(type, Assert.Single(slot.AllowedExaminationTypes).Id);
    }

    [Fact]
    public async Task Book_WithAllowedType_MarksSlotBlocked()
    {
        var hospitalId = SeedHospital();
        var allowed = SeedType("Consultation");
        LinkType(hospitalId, allowed);
        var slot = SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));

        var result = await _controller.Book(hospitalId, slot.Id, BookingRequest(allowed), "en");

        var ok = Assert.IsType<OkObjectResult>(result);
        var dto = Assert.IsType<PublicBookingResultDto>(ok.Value);
        Assert.Equal("BLOCKED", dto.Status);
        Assert.Equal(allowed, dto.ExaminationTypeId);
    }

    [Fact]
    public async Task Book_WithNewPerson_DefersPersonCreationUntilConfirmation()
    {
        var hospitalId = SeedHospital();
        var type = SeedType("Consultation");
        LinkType(hospitalId, type);
        var slot = SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));

        var result = await _controller.Book(hospitalId, slot.Id, BookingRequest(type), "en");

        Assert.IsType<OkObjectResult>(result);
        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        Assert.Equal(SlotStatus.Blocked, stored.Status);
        Assert.Null(stored.PersonId);
        Assert.Equal("Jan", stored.PendingFirstName);
        Assert.Equal("Novak", stored.PendingLastName);
        Assert.Equal("jan@example.com", stored.PendingEmail);
        Assert.Equal("+420777000000", stored.PendingPhoneNumber);
        Assert.Equal(0, await _context.Persons.CountAsync());
    }

    [Fact]
    public async Task Book_SecondTime_ReturnsConflict()
    {
        var hospitalId = SeedHospital();
        var type = SeedType("Consultation");
        LinkType(hospitalId, type);
        var slot = SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));

        await _controller.Book(hospitalId, slot.Id, BookingRequest(type), "en");
        var second = await _controller.Book(hospitalId, slot.Id, BookingRequest(type), "en");

        Assert.IsType<ConflictObjectResult>(second);
    }

    [Fact]
    public async Task Book_WithTypeOutsideHospitalList_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var allowed = SeedType("Consultation");
        var other = SeedType("Ultrasound");
        LinkType(hospitalId, allowed);
        var slot = SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));

        var result = await _controller.Book(hospitalId, slot.Id, BookingRequest(other), "en");

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(SlotStatus.Available,
            (await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id)).Status);
    }

    [Fact]
    public async Task Book_ForAnotherHospital_ReturnsNotFound()
    {
        var hospitalId = SeedHospital();
        var otherHospitalId = SeedHospital();
        var type = SeedType("Consultation");
        LinkType(hospitalId, type);
        var slot = SeedSlot(hospitalId, DateTime.UtcNow.AddDays(1));

        var result = await _controller.Book(otherHospitalId, slot.Id, BookingRequest(type), "en");

        Assert.IsType<NotFoundObjectResult>(result);
    }
}
