using System.Text;
using DatabaseAPI.APIModels;
using DatabaseAPI.Controllers;
using DatabaseAPI.Data;
using DatabaseAPI.DatabaseModels;
using DatabaseAPI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace DatabaseAPI.Tests.Controllers;

/// <summary>
/// Risky-path coverage for reservation slots: overlap rejection (full,
/// partial and adjacent ranges), validate state transitions
/// (block/confirm/reject/release) and copy-day rules.
/// </summary>
public class ReservationSlotsControllerTests : IDisposable
{
    private readonly DatabaseContext _context;
    private readonly Mock<IEmployeeScopeService> _scopeMock = new();
    private readonly Mock<IEmailService> _emailMock = new();
    private readonly Mock<ICommunicationTemplateService> _templateMock = new();
    private readonly ReservationSlotsController _controller;

    public ReservationSlotsControllerTests()
    {
        var options = new DbContextOptionsBuilder<DatabaseContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new DatabaseContext(options);

        var actorCountryMock = new Mock<IActorCountryContextService>();
        actorCountryMock.Setup(service => service.GetActorCountryCodeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync("CZ");

        SetActorRoles("SysAdmin");

        _controller = new ReservationSlotsController(
            _context,
            NullLogger<ReservationSlotsController>.Instance,
            actorCountryMock.Object,
            _scopeMock.Object,
            new Mock<IVisitService>().Object,
            new IntakeFormLinkService(_context),
            _emailMock.Object,
            _templateMock.Object,
            new ReservationSlotBookingService(_context, new PersonMatchingService(_context)),
            new ReservationDayPdfService());
    }

    private void SetActor(
        IReadOnlyList<string> roles,
        IReadOnlyList<int>? hospitalIds = null,
        IReadOnlyList<int>? countryScopeIds = null)
    {
        _scopeMock.Setup(s => s.GetActorScopeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActorScope(
                1,
                roles,
                hospitalIds ?? new List<int>(),
                countryScopeIds ?? new List<int>()));
    }

    private void SetActorRoles(params string[] roles) => SetActor(roles);

    public void Dispose()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    private int SeedHospital(bool active = true, int countryScopeId = 203)
    {
        var hospital = new Hospital { Name = "Test Hospital", Active = active, CountryScopeId = countryScopeId };
        _context.Hospitals.Add(hospital);
        _context.SaveChanges();
        return hospital.Id;
    }

    private ReservationSlot SeedSlot(
        int hospitalId,
        DateTime start,
        DateTime end,
        SlotStatus status = SlotStatus.Available,
        int? personId = null,
        int? examinationTypeId = null,
        int? doctorId = null)
    {
        var slot = new ReservationSlot
        {
            HospitalId = hospitalId,
            StartDateTime = start,
            EndDateTime = end,
            Status = status,
            PersonId = personId,
            ExaminationTypeId = examinationTypeId,
            DoctorId = doctorId,
            CountryCode = "CZ"
        };
        _context.ReservationSlots.Add(slot);
        _context.SaveChanges();
        return slot;
    }

    private Person SeedPersonWithContacts(string firstName, string email, string phone)
    {
        var person = new Person
        {
            FirstName = firstName,
            LastName = "Kralova",
            UID = Guid.NewGuid().ToString("N")[..10],
            Gender = "F",
            CountryCode = "CZ",
            Active = true
        };
        _context.Persons.Add(person);
        _context.SaveChanges();

        var contact = new Contact();
        _context.Contacts.Add(contact);
        _context.SaveChanges();

        _context.ContactToObjects.Add(new ContactToObject
        {
            ContactId = contact.Id,
            ObjectId = person.Id,
            ObjectType = ContactObjectType.Person,
            PersonId = person.Id
        });
        _context.ContactEmails.Add(new ContactEmail { ContactId = contact.Id, Email = email });
        _context.ContactPhoneNumbers.Add(new ContactPhoneNumber { ContactId = contact.Id, PhoneNumber = phone });
        _context.Patients.Add(new Patient
        {
            PersonId = person.Id,
            BirthDate = new DateTime(1990, 1, 1),
            CountryCode = "CZ"
        });
        _context.SaveChanges();
        return person;
    }

    private int SeedExaminationType(string name = "Mamograf")
    {
        var type = new ExaminationType { NameTranslation = new Translation { EN = name } };
        _context.ExaminationTypes.Add(type);
        _context.SaveChanges();
        return type.Id;
    }

    private readonly DateTime _base = new(2026, 11, 3, 8, 0, 0, DateTimeKind.Utc);

    // ---- CreateSlots: overlap matrix ----

    [Fact]
    public async Task CreateSlots_WithEmptyRequest_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>()
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task CreateSlots_WithUnknownHospital_ReturnsNotFound()
    {
        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = 99999,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1) }
            }
        });

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task CreateSlots_WithInvertedTimes_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base.AddHours(1), EndDateTime = _base }
            }
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task CreateSlots_WithValidSlots_CreatesAll()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1), PublicNote = "morning" },
                new() { StartDateTime = _base.AddHours(1), EndDateTime = _base.AddHours(2) }
            }
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var created = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        Assert.Equal(2, created.Count);
        Assert.Equal(2, await _context.ReservationSlots.CountAsync());
        Assert.Equal("morning", created[0].PublicNote);
    }

    [Theory]
    [InlineData(0, 60)]   // exact same range
    [InlineData(30, 90)]  // overlaps end
    [InlineData(-30, 30)] // overlaps start
    [InlineData(-15, 75)] // contains existing slot
    [InlineData(15, 45)]  // contained within existing slot
    public async Task CreateSlots_OverlappingExistingSlot_ReturnsBadRequest(int startOffsetMinutes, int endOffsetMinutes)
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new()
                {
                    StartDateTime = _base.AddMinutes(startOffsetMinutes),
                    EndDateTime = _base.AddMinutes(endOffsetMinutes)
                }
            }
        });

        var badRequest = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Contains("overlaps", badRequest.Value?.ToString());
    }

    [Theory]
    [InlineData(-60, 0)] // ends exactly when existing starts
    [InlineData(60, 120)] // starts exactly when existing ends
    public async Task CreateSlots_AdjacentToExistingSlot_IsAllowed(int startOffsetMinutes, int endOffsetMinutes)
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new()
                {
                    StartDateTime = _base.AddMinutes(startOffsetMinutes),
                    EndDateTime = _base.AddMinutes(endOffsetMinutes)
                }
            }
        });

        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task CreateSlots_OverlapInSameBatch_ReturnsBadRequest_DoesNotPersistPartially()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(2) },
                new() { StartDateTime = _base.AddHours(1), EndDateTime = _base.AddHours(3) } // overlaps previous one in the batch
            }
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(0, await _context.ReservationSlots.CountAsync());
    }

    [Fact]
    public async Task CreateSlots_OverlappingOtherHospital_IsAllowed()
    {
        var hospitalId = SeedHospital();
        var otherHospitalId = SeedHospital();
        SeedSlot(otherHospitalId, _base, _base.AddHours(1));

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1) }
            }
        });

        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task CreateSlots_OverlappingUnavailableSlot_IsAllowed()
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Unavailable);

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1) }
            }
        });

        Assert.IsType<OkObjectResult>(result.Result);
    }

    // ---- GetByHospital ----

    [Fact]
    public async Task GetByHospital_FiltersByDateRangeAndStatus()
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base, _base.AddHours(1));
        SeedSlot(hospitalId, _base.AddDays(2), _base.AddDays(2).AddHours(1), status: SlotStatus.Blocked);
        SeedSlot(hospitalId, _base.AddDays(10), _base.AddDays(10).AddHours(1));

        var result = await _controller.GetByHospital(
            hospitalId,
            from: _base.AddDays(1),
            to: _base.AddDays(3),
            status: "BLOCKED");

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var slots = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        Assert.Single(slots);
        Assert.Equal("BLOCKED", slots[0].Status);
    }

    [Fact]
    public async Task GetByHospital_ReturnsSlotsOrderedByStartTime()
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base.AddHours(4), _base.AddHours(5));
        SeedSlot(hospitalId, _base, _base.AddHours(1));
        SeedSlot(hospitalId, _base.AddHours(2), _base.AddHours(3));

        var result = await _controller.GetByHospital(hospitalId, null, null, null);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var slots = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        Assert.Equal(3, slots.Count);
        Assert.True(slots[0].StartDateTime < slots[1].StartDateTime);
        Assert.True(slots[1].StartDateTime < slots[2].StartDateTime);
    }

    // ---- Block / Confirm / Reject / Release lifecycle ----

    [Fact]
    public async Task BlockSlot_OnAvailableSlot_BlocksWithPersonAndType()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        var examinationTypeId = SeedExaminationType();
        var person = new Person { FirstName = "Eva", LastName = "Kralova", UID = "00000010", Gender = "F", CountryCode = "CZ" };
        _context.Persons.Add(person);
        _context.SaveChanges();

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            PersonId = person.Id,
            ExaminationTypeId = examinationTypeId
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("BLOCKED", dto.Status);
        Assert.Equal("Eva Kralova", dto.PersonName);
        Assert.Equal("Mamograf", dto.ExaminationTypeName);
    }

    [Fact]
    public async Task BlockSlot_OnBlockedSlot_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked);

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            PersonId = 1,
            ExaminationTypeId = 1
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task BlockSlot_WithNewPerson_CreatesPersonAndContact()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        var examinationTypeId = SeedExaminationType();

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            NewPerson = new BlockReservationSlotPersonRequest
            {
                FirstName = "Anna",
                LastName = "Dvorakova",
                Email = "anna@example.com",
                PhoneNumber = "777000111"
            },
            ExaminationTypeId = examinationTypeId
        });

        Assert.IsType<OkObjectResult>(result.Result);
        var person = await _context.Persons.SingleAsync(p => p.FirstName == "Anna");
        Assert.StartsWith("res-", person.UID);
        var email = await _context.ContactToObjects
            .Where(cto => cto.ObjectId == person.Id)
            .Join(_context.ContactEmails, cto => cto.ContactId, ce => ce.ContactId, (_, ce) => ce.Email)
            .SingleAsync();
        Assert.Equal("anna@example.com", email);
    }

    [Fact]
    public async Task BlockSlot_WithNewPersonMatchingBothContacts_ReusesExistingPerson()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        var examinationTypeId = SeedExaminationType();
        var existing = SeedPersonWithContacts("Eva", "eva@example.com", "777 123 456");

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            NewPerson = new BlockReservationSlotPersonRequest
            {
                FirstName = "Eva",
                LastName = "Kralova",
                Email = "EVA@example.com",
                PhoneNumber = "777123456"
            },
            ExaminationTypeId = examinationTypeId
        });

        Assert.IsType<OkObjectResult>(result.Result);
        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        Assert.Equal(existing.Id, stored.PersonId);
        Assert.Equal(1, await _context.Persons.CountAsync());
    }

    [Fact]
    public async Task BlockSlot_WithAmbiguousContacts_CreatesNewPerson()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        var examinationTypeId = SeedExaminationType();
        SeedPersonWithContacts("Eva", "shared@example.com", "777123456");
        SeedPersonWithContacts("Eva", "shared@example.com", "777 123 456");

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            NewPerson = new BlockReservationSlotPersonRequest
            {
                FirstName = "Anna",
                LastName = "Dvorakova",
                Email = "shared@example.com",
                PhoneNumber = "777123456"
            },
            ExaminationTypeId = examinationTypeId
        });

        Assert.IsType<OkObjectResult>(result.Result);
        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        var bookedPerson = await _context.Persons.SingleAsync(p => p.Id == stored.PersonId);
        Assert.Equal("Anna", bookedPerson.FirstName);
        Assert.Equal(3, await _context.Persons.CountAsync());
    }

    [Fact]
    public async Task CreateIntakeLink_ForBookedSlot_ReturnsUsableLink()
    {
        var hospitalId = SeedHospital();
        var person = SeedPersonWithContacts("Eva", "eva@example.com", "777123456");
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), SlotStatus.Reserved, person.Id);

        var result = await _controller.CreateIntakeLink(slot.Id);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<IntakeFormLinkDto>(ok.Value);
        var link = await _context.IntakeFormLinks.SingleAsync();
        Assert.Equal(slot.Id, link.ReservationSlotId);
        Assert.Equal(person.Id, link.PersonId);
        Assert.EndsWith(dto.Token, dto.IntakePath);
    }

    [Fact]
    public async Task CreateIntakeLink_WithoutBookedPerson_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.CreateIntakeLink(slot.Id);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task BlockSlot_WithNeitherPersonIdNorNewPerson_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        SeedExaminationType();

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            ExaminationTypeId = 1
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task ConfirmSlot_OnBlockedSlot_MarksReservedWithDoctor()
    {
        var hospitalId = SeedHospital();
        var patient = new Person { FirstName = "Eva", LastName = "Kralova", UID = "00000010", Gender = "F", CountryCode = "CZ", Active = true };
        _context.Persons.Add(patient);
        await _context.SaveChangesAsync();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked, personId: patient.Id);
        var person = new Person { FirstName = "MUDr", LastName = "Doktor", UID = "00000011", Gender = "M", CountryCode = "CZ", Active = true };
        _context.Persons.Add(person);
        await _context.SaveChangesAsync();
        var doctor = new Employee { PersonId = person.Id, PasswordHash = "x", Salt = "s" };
        _context.Employees.Add(doctor);
        await _context.SaveChangesAsync();

        var result = await _controller.ConfirmSlot(slot.Id, new ConfirmReservationSlotRequest
        {
            DoctorId = doctor.Id
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("RESERVED", dto.Status);
        Assert.Equal(doctor.Id, dto.DoctorId);
    }

    [Fact]
    public async Task ConfirmSlot_ForPendingRequest_CreatesPersonAndClearsPendingContact()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked);
        slot.PendingFirstName = "Anna";
        slot.PendingLastName = "Dvorakova";
        slot.PendingEmail = "anna@example.com";
        slot.PendingPhoneNumber = "777000111";
        await _context.SaveChangesAsync();

        var doctorPerson = new Person { FirstName = "MUDr", LastName = "Doktor", UID = "00000013", Gender = "M", CountryCode = "CZ", Active = true };
        _context.Persons.Add(doctorPerson);
        await _context.SaveChangesAsync();
        var doctor = new Employee { PersonId = doctorPerson.Id, PasswordHash = "x", Salt = "s" };
        _context.Employees.Add(doctor);
        await _context.SaveChangesAsync();

        var result = await _controller.ConfirmSlot(slot.Id, new ConfirmReservationSlotRequest { DoctorId = doctor.Id });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("RESERVED", dto.Status);
        Assert.NotNull(dto.PersonId);
        Assert.Equal("Anna Dvorakova", dto.PersonName);
        Assert.False(dto.HasPendingPerson);

        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        Assert.NotNull(stored.PersonId);
        Assert.Null(stored.PendingFirstName);
        Assert.Null(stored.PendingEmail);
        Assert.True(await _context.Persons.AnyAsync(p => p.FirstName == "Anna"));
        Assert.True(await _context.ContactEmails.AnyAsync(e => e.Email == "anna@example.com"));
    }

    [Fact]
    public async Task ConfirmSlot_WithoutPersonOrPendingContact_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked);
        var doctorPerson = new Person { FirstName = "MUDr", LastName = "Doktor", UID = "00000014", Gender = "M", CountryCode = "CZ", Active = true };
        _context.Persons.Add(doctorPerson);
        await _context.SaveChangesAsync();
        var doctor = new Employee { PersonId = doctorPerson.Id, PasswordHash = "x", Salt = "s" };
        _context.Employees.Add(doctor);
        await _context.SaveChangesAsync();

        var result = await _controller.ConfirmSlot(slot.Id, new ConfirmReservationSlotRequest { DoctorId = doctor.Id });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(SlotStatus.Blocked,
            (await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id)).Status);
    }

    [Fact]
    public async Task RejectSlot_ForPendingRequest_ClearsPendingContact()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked);
        slot.PendingFirstName = "Anna";
        slot.PendingLastName = "Dvorakova";
        slot.PendingEmail = "anna@example.com";
        slot.PendingPhoneNumber = "777000111";
        await _context.SaveChangesAsync();

        var result = await _controller.RejectSlot(slot.Id);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("AVAILABLE", dto.Status);
        Assert.False(dto.HasPendingPerson);

        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        Assert.Null(stored.PersonId);
        Assert.Null(stored.PendingFirstName);
        Assert.Null(stored.PendingLastName);
        Assert.Null(stored.PendingEmail);
        Assert.Null(stored.PendingPhoneNumber);
    }

    [Fact]
    public async Task UpdateSlot_ForPendingRequest_KeepsPendingContactOnNoteEdit()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked);
        slot.PendingFirstName = "Anna";
        slot.PendingLastName = "Dvorakova";
        slot.PendingEmail = "anna@example.com";
        await _context.SaveChangesAsync();

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            PublicNote = "changed",
            Status = "BLOCKED"
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("BLOCKED", dto.Status);
        Assert.True(dto.HasPendingPerson);
        Assert.Equal("anna@example.com", dto.PendingPersonEmail);
        Assert.Equal("changed", dto.PublicNote);
    }

    [Fact]
    public async Task ConfirmSlot_SendsConfirmedTemplateToThePerson()
    {
        var hospitalId = SeedHospital();
        var person = SeedPersonWithContacts("Eva", "eva@example.com", "+420777123456");
        var slot = SeedSlot(
            hospitalId, _base, _base.AddHours(1),
            status: SlotStatus.Blocked, personId: person.Id);
        var doctorPerson = new Person { FirstName = "MUDr", LastName = "Doktor", UID = "00000012", Gender = "M", CountryCode = "CZ", Active = true };
        _context.Persons.Add(doctorPerson);
        await _context.SaveChangesAsync();
        var doctor = new Employee { PersonId = doctorPerson.Id, PasswordHash = "x", Salt = "s" };
        _context.Employees.Add(doctor);
        await _context.SaveChangesAsync();

        _templateMock
            .Setup(service => service.ResolveAsync(
                CommunicationTemplateCodes.ReservationConfirmed,
                CommunicationChannels.Email,
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CommunicationTemplate
            {
                Code = CommunicationTemplateCodes.ReservationConfirmed,
                Channel = CommunicationChannels.Email,
                Language = "cs",
                Subject = "Potvrzeni",
                Body = "Telo {{patientName}}"
            });
        _templateMock
            .Setup(service => service.Render(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string?>>()))
            .Returns("Rendered confirmation");

        var result = await _controller.ConfirmSlot(slot.Id, new ConfirmReservationSlotRequest { DoctorId = doctor.Id });

        Assert.IsType<OkObjectResult>(result.Result);
        _emailMock.Verify(service => service.SendTemplatedAsync(
            "eva@example.com",
            "Potvrzeni",
            "Rendered confirmation",
            EmailLogKinds.ReservationConfirmed,
            It.Is<EmailLogContext>(context => context.ReservationSlotId == slot.Id)), Times.Once);
    }

    [Fact]
    public async Task RejectSlot_SendsCancellationTemplateWhenPersonIsKnown()
    {
        var hospitalId = SeedHospital();
        var person = SeedPersonWithContacts("Eva", "eva@example.com", "+420777123456");
        var slot = SeedSlot(
            hospitalId, _base, _base.AddHours(1),
            status: SlotStatus.Blocked, personId: person.Id,
            examinationTypeId: SeedExaminationType());

        _templateMock
            .Setup(service => service.ResolveAsync(
                CommunicationTemplateCodes.ReservationCancelled,
                CommunicationChannels.Email,
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<int?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CommunicationTemplate
            {
                Code = CommunicationTemplateCodes.ReservationCancelled,
                Channel = CommunicationChannels.Email,
                Language = "cs",
                Subject = "Zruseni",
                Body = "Telo"
            });
        _templateMock
            .Setup(service => service.Render(It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string?>>()))
            .Returns("Rendered cancellation");

        var result = await _controller.RejectSlot(slot.Id);

        Assert.IsType<OkObjectResult>(result.Result);
        _emailMock.Verify(service => service.SendTemplatedAsync(
            "eva@example.com",
            "Zruseni",
            "Rendered cancellation",
            EmailLogKinds.ReservationCancelled,
            It.IsAny<EmailLogContext>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmSlot_OnAvailableSlot_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.ConfirmSlot(slot.Id, new ConfirmReservationSlotRequest { DoctorId = 1 });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task RejectSlot_OnBlockedSlot_ReleasesItToAvailable()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Blocked, personId: 1, examinationTypeId: 1);

        var result = await _controller.RejectSlot(slot.Id);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("AVAILABLE", dto.Status);
        Assert.Null(dto.PersonId);
        Assert.Null(dto.ExaminationTypeId);
    }

    [Fact]
    public async Task ReleaseSlot_OnAvailableSlot_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.ReleaseSlot(slot.Id);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task ReleaseSlot_OnReservedSlot_ClearsReservation()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1), status: SlotStatus.Reserved, personId: 1, examinationTypeId: 1);

        var result = await _controller.ReleaseSlot(slot.Id);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("AVAILABLE", dto.Status);
        Assert.Null(dto.PersonId);
        Assert.Null(dto.DoctorId);
        Assert.Null(dto.ExaminationTypeId);
    }

    // ---- CopyDay ----

    [Fact]
    public async Task CopyDay_ToSameDay_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CopyDaySlots(hospitalId, new CopyReservationSlotsDayRequest
        {
            SourceDate = _base,
            TargetDate = _base
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task CopyDay_FromEmptyDay_ReturnsNotFound()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CopyDaySlots(hospitalId, new CopyReservationSlotsDayRequest
        {
            SourceDate = _base,
            TargetDate = _base.AddDays(1)
        });

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task CopyDay_WithExistingTargetSlots_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base.AddHours(1), _base.AddHours(2));
        SeedSlot(hospitalId, _base.AddDays(1).AddHours(3), _base.AddDays(1).AddHours(4));

        var result = await _controller.CopyDaySlots(hospitalId, new CopyReservationSlotsDayRequest
        {
            SourceDate = _base,
            TargetDate = _base.AddDays(1)
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task CopyDay_CopiesSlotsWithCorrectOffset_ResetsBlockedToAvailable()
    {
        var hospitalId = SeedHospital();
        var slot1 = SeedSlot(hospitalId, _base.AddHours(1), _base.AddHours(2), status: SlotStatus.Blocked, personId: 1, examinationTypeId: 1);
        var slot2 = SeedSlot(hospitalId, _base.AddHours(3), _base.AddHours(4));

        var result = await _controller.CopyDaySlots(hospitalId, new CopyReservationSlotsDayRequest
        {
            SourceDate = _base,
            TargetDate = _base.AddDays(7)
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var copied = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        Assert.Equal(2, copied.Count);
        Assert.True(copied[0].StartDateTime > _base.AddDays(7));
        Assert.True(copied[0].StartDateTime < _base.AddDays(8));
        Assert.Equal(slot1.PublicNote ?? copied[0].PublicNote, copied[0].PublicNote);
        // Blocked/Reserved slots are always copied as Available (fresh day, no people copied)
        Assert.All(copied, dto => Assert.Equal("AVAILABLE", dto.Status));
        Assert.All(copied, dto => Assert.Null(dto.PersonId));
    }

    [Fact]
    public async Task CopyDay_WithPreserveStatus_KeepsAvailableAndUnavailable()
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base.AddHours(1), _base.AddHours(2), status: SlotStatus.Unavailable);

        var result = await _controller.CopyDaySlots(hospitalId, new CopyReservationSlotsDayRequest
        {
            SourceDate = _base,
            TargetDate = _base.AddDays(7),
            PreserveStatus = true
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var copied = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        Assert.Equal("UNAVAILABLE", copied[0].Status);
    }

    // ---- Update / Delete ----

    [Fact]
    public async Task UpdateSlot_UpdatesTimesAndNotes()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            StartDateTime = _base.AddHours(2),
            EndDateTime = _base.AddHours(3),
            PublicNote = "changed",
            Status = "UNAVAILABLE"
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal(_base.AddHours(2), dto.StartDateTime);
        Assert.Equal("changed", dto.PublicNote);
        Assert.Equal("UNAVAILABLE", dto.Status);
    }

    [Fact]
    public async Task UpdateSlot_ForMissingSlot_ReturnsNotFound()
    {
        var result = await _controller.UpdateSlot(99999, new UpdateReservationSlotRequest());

        Assert.IsType<NotFoundObjectResult>(result.Result);
    }

    [Fact]
    public async Task UpdateSlot_OverlappingAnotherSlot_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        SeedSlot(hospitalId, _base.AddHours(2), _base.AddHours(3));

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            StartDateTime = _base.AddHours(2).AddMinutes(30),
            EndDateTime = _base.AddHours(3).AddMinutes(30)
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        Assert.Equal(_base, stored.StartDateTime);
    }

    [Fact]
    public async Task UpdateSlot_AdjacentToAnotherSlot_IsAllowed()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        SeedSlot(hospitalId, _base.AddHours(2), _base.AddHours(3));

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            StartDateTime = _base.AddHours(1),
            EndDateTime = _base.AddHours(2)
        });

        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task UpdateSlot_WithInvertedTimes_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            StartDateTime = _base.AddHours(2),
            EndDateTime = _base.AddHours(1)
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task UpdateSlot_ToReservedWithoutDoctor_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(
            hospitalId, _base, _base.AddHours(1),
            status: SlotStatus.Blocked, personId: 42);

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            Status = "RESERVED"
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(SlotStatus.Blocked,
            (await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id)).Status);
    }

    [Fact]
    public async Task UpdateSlot_ToAvailable_ClearsBooking()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(
            hospitalId, _base, _base.AddHours(1),
            status: SlotStatus.Blocked, personId: 42,
            examinationTypeId: 7, doctorId: 9);

        var result = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            Status = "AVAILABLE"
        });

        Assert.IsType<OkObjectResult>(result.Result);
        var stored = await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id);
        Assert.Equal(SlotStatus.Available, stored.Status);
        Assert.Null(stored.PersonId);
        Assert.Null(stored.DoctorId);
        Assert.Null(stored.ExaminationTypeId);
    }

    [Fact]
    public async Task DeleteSlot_RemovesSlot()
    {
        var hospitalId = SeedHospital();
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.DeleteSlot(slot.Id);

        Assert.IsType<NoContentResult>(result);
        Assert.False(await _context.ReservationSlots.AnyAsync(s => s.Id == slot.Id));
    }

    [Fact]
    public async Task DeleteSlot_ForMissingSlot_ReturnsNotFound()
    {
        var result = await _controller.DeleteSlot(99999);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    // ---- ParseSlotStatus fallback ----

    [Fact]
    public async Task CreateSlots_WithUnknownStatus_DefaultsToAvailable()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1), Status = "GARBAGE" }
            }
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var created = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        Assert.Equal("AVAILABLE", created[0].Status);
    }

    // ---- Actor scope (Center Admin own centers / Country Admin countries) ----

    [Fact]
    public async Task CenterAdmin_CanReadOwnCenterSlots()
    {
        var ownCenter = SeedHospital();
        SeedSlot(ownCenter, _base, _base.AddHours(1));
        SetActor(new[] { "Center Admin" }, hospitalIds: new[] { ownCenter });

        var result = await _controller.GetByHospital(ownCenter, null, null, null);

        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task CenterAdmin_CannotReadForeignCenterSlots()
    {
        var ownCenter = SeedHospital();
        var foreignCenter = SeedHospital();
        SetActor(new[] { "Center Admin" }, hospitalIds: new[] { ownCenter });

        var result = await _controller.GetByHospital(foreignCenter, null, null, null);

        var forbidden = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(403, forbidden.StatusCode);
    }

    [Fact]
    public async Task CenterAdmin_CannotCreateSlotsForForeignCenter()
    {
        var ownCenter = SeedHospital();
        var foreignCenter = SeedHospital();
        SetActor(new[] { "Center Admin" }, hospitalIds: new[] { ownCenter });

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = foreignCenter,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1) }
            }
        });

        var forbidden = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(403, forbidden.StatusCode);
    }

    [Fact]
    public async Task CountryAdmin_CanReadSlotsInAdministeredCountry()
    {
        var germanCenter = SeedHospital(countryScopeId: 276);
        SeedSlot(germanCenter, _base, _base.AddHours(1));
        SetActor(new[] { "Country Admin" }, countryScopeIds: new[] { 276 });

        var result = await _controller.GetByHospital(germanCenter, null, null, null);

        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task CountryAdmin_CannotReadSlotsOutsideAdministeredCountries()
    {
        var czechCenter = SeedHospital(countryScopeId: 203);
        SetActor(new[] { "Country Admin" }, countryScopeIds: new[] { 276 });

        var result = await _controller.GetByHospital(czechCenter, null, null, null);

        var forbidden = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(403, forbidden.StatusCode);
    }

    // ---- Per-slot allowed examination types ----

    private int SeedExaminationTypeWithTranslation(string en, string? cs = null)
    {
        var type = new ExaminationType { NameTranslation = new Translation { EN = en, CS = cs } };
        _context.ExaminationTypes.Add(type);
        _context.SaveChanges();
        return type.Id;
    }

    private void LinkHospitalExaminationType(int hospitalId, int examinationTypeId)
    {
        _context.HospitalExaminationTypes.Add(new HospitalExaminationType
        {
            HospitalId = hospitalId,
            ExaminationTypeId = examinationTypeId
        });
        _context.SaveChanges();
    }

    [Fact]
    public async Task CreateSlots_WithAllowedExaminationTypes_PersistsAndReturnsLocalizedNames()
    {
        var hospitalId = SeedHospital();
        var consultation = SeedExaminationTypeWithTranslation("Consultation", "Konzultace");
        var ultrasound = SeedExaminationTypeWithTranslation("Ultrasound", "Ultrazvuk");
        LinkHospitalExaminationType(hospitalId, consultation);
        LinkHospitalExaminationType(hospitalId, ultrasound);

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Language = "cs",
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new()
                {
                    StartDateTime = _base,
                    EndDateTime = _base.AddHours(1),
                    AllowedExaminationTypeIds = new List<int> { consultation }
                }
            }
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var created = Assert.IsType<List<ReservationSlotDto>>(ok.Value);
        var dto = Assert.Single(created);
        Assert.False(dto.AllowsAnyExaminationType);
        var option = Assert.Single(dto.AllowedExaminationTypes);
        Assert.Equal(consultation, option.Id);
        Assert.Equal("Konzultace", option.Name);
        Assert.Equal(1, await _context.ReservationSlotExaminationTypes.CountAsync());
    }

    [Fact]
    public async Task CreateSlots_WithoutAllowedTypes_AllowsAnyType()
    {
        var hospitalId = SeedHospital();
        SeedExaminationType("Consultation");

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1) }
            }
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.Single(Assert.IsType<List<ReservationSlotDto>>(ok.Value));
        Assert.True(dto.AllowsAnyExaminationType);
        Assert.Empty(dto.AllowedExaminationTypes);
    }

    [Fact]
    public async Task CreateSlots_WithBlockedStatus_ReturnsBadRequestAndPersistsNothing()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new() { StartDateTime = _base, EndDateTime = _base.AddHours(1), Status = "BLOCKED" }
            }
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(0, await _context.ReservationSlots.CountAsync());
    }

    [Fact]
    public async Task CreateSlots_WithTypeOutsideHospitalList_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var allowed = SeedExaminationType("Allowed");
        var other = SeedExaminationType("Other");
        LinkHospitalExaminationType(hospitalId, allowed);

        var result = await _controller.CreateSlots(new CreateReservationSlotsRequest
        {
            HospitalId = hospitalId,
            Slots = new List<CreateReservationSlotItemRequest>
            {
                new()
                {
                    StartDateTime = _base,
                    EndDateTime = _base.AddHours(1),
                    AllowedExaminationTypeIds = new List<int> { other }
                }
            }
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(0, await _context.ReservationSlots.CountAsync());
    }

    [Fact]
    public async Task UpdateSlot_SetsAndClearsAllowedExaminationTypes()
    {
        var hospitalId = SeedHospital();
        var consultation = SeedExaminationType("Consultation");
        LinkHospitalExaminationType(hospitalId, consultation);
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));

        var setResult = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            AllowedExaminationTypeIds = new List<int> { consultation }
        });

        var setOk = Assert.IsType<OkObjectResult>(setResult.Result);
        var setDto = Assert.IsType<ReservationSlotDto>(setOk.Value);
        Assert.False(setDto.AllowsAnyExaminationType);
        Assert.Equal(1, await _context.ReservationSlotExaminationTypes.CountAsync());

        var clearResult = await _controller.UpdateSlot(slot.Id, new UpdateReservationSlotRequest
        {
            AllowedExaminationTypeIds = new List<int>()
        });

        var clearOk = Assert.IsType<OkObjectResult>(clearResult.Result);
        var clearDto = Assert.IsType<ReservationSlotDto>(clearOk.Value);
        Assert.True(clearDto.AllowsAnyExaminationType);
        Assert.Equal(0, await _context.ReservationSlotExaminationTypes.CountAsync());
    }

    [Fact]
    public async Task ReleaseSlot_KeepsAllowedTypesButClearsBookedType()
    {
        var hospitalId = SeedHospital();
        var consultation = SeedExaminationType("Consultation");
        LinkHospitalExaminationType(hospitalId, consultation);
        var slot = SeedSlot(
            hospitalId, _base, _base.AddHours(1),
            status: SlotStatus.Reserved, personId: 1, examinationTypeId: consultation);
        _context.ReservationSlotExaminationTypes.Add(new ReservationSlotExaminationType
        {
            ReservationSlotId = slot.Id,
            ExaminationTypeId = consultation
        });
        _context.SaveChanges();

        var result = await _controller.ReleaseSlot(slot.Id);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Null(dto.ExaminationTypeId);
        Assert.False(dto.AllowsAnyExaminationType);
        Assert.Equal(consultation, Assert.Single(dto.AllowedExaminationTypes).Id);
    }

    [Fact]
    public async Task CopyDay_CopiesAllowedExaminationTypes()
    {
        var hospitalId = SeedHospital();
        var consultation = SeedExaminationType("Consultation");
        LinkHospitalExaminationType(hospitalId, consultation);
        var slot = SeedSlot(hospitalId, _base.AddHours(1), _base.AddHours(2));
        _context.ReservationSlotExaminationTypes.Add(new ReservationSlotExaminationType
        {
            ReservationSlotId = slot.Id,
            ExaminationTypeId = consultation
        });
        _context.SaveChanges();

        var result = await _controller.CopyDaySlots(hospitalId, new CopyReservationSlotsDayRequest
        {
            SourceDate = _base,
            TargetDate = _base.AddDays(7)
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var copied = Assert.Single(Assert.IsType<List<ReservationSlotDto>>(ok.Value));
        Assert.Equal(consultation, Assert.Single(copied.AllowedExaminationTypes).Id);
        Assert.Equal(2, await _context.ReservationSlotExaminationTypes.CountAsync());
    }

    [Fact]
    public async Task GetByHospital_ReturnsUtcDateTimes()
    {
        var hospitalId = SeedHospital();
        SeedSlot(hospitalId, _base, _base.AddHours(1));

        var result = await _controller.GetByHospital(hospitalId, null, null, null);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.Single(Assert.IsType<List<ReservationSlotDto>>(ok.Value));
        Assert.Equal(DateTimeKind.Utc, dto.StartDateTime.Kind);
        Assert.Equal(DateTimeKind.Utc, dto.EndDateTime.Kind);
    }

    [Fact]
    public async Task BlockSlot_WithTypeOutsideSlotAllowedSet_ReturnsBadRequest()
    {
        var hospitalId = SeedHospital();
        var allowed = SeedExaminationType("Consultation");
        var other = SeedExaminationType("Ultrasound");
        LinkHospitalExaminationType(hospitalId, allowed);
        LinkHospitalExaminationType(hospitalId, other);
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        _context.ReservationSlotExaminationTypes.Add(new ReservationSlotExaminationType
        {
            ReservationSlotId = slot.Id,
            ExaminationTypeId = allowed
        });
        var person = new Person { FirstName = "Eva", LastName = "Kralova", UID = "00000020", Gender = "F", CountryCode = "CZ" };
        _context.Persons.Add(person);
        _context.SaveChanges();

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            PersonId = person.Id,
            ExaminationTypeId = other
        });

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(SlotStatus.Available, (await _context.ReservationSlots.SingleAsync(s => s.Id == slot.Id)).Status);
    }

    [Fact]
    public async Task BlockSlot_WithTypeInSlotAllowedSet_BlocksSlot()
    {
        var hospitalId = SeedHospital();
        var allowed = SeedExaminationType("Consultation");
        LinkHospitalExaminationType(hospitalId, allowed);
        var slot = SeedSlot(hospitalId, _base, _base.AddHours(1));
        _context.ReservationSlotExaminationTypes.Add(new ReservationSlotExaminationType
        {
            ReservationSlotId = slot.Id,
            ExaminationTypeId = allowed
        });
        var person = new Person { FirstName = "Eva", LastName = "Kralova", UID = "00000021", Gender = "F", CountryCode = "CZ" };
        _context.Persons.Add(person);
        _context.SaveChanges();

        var result = await _controller.BlockSlot(slot.Id, new BlockReservationSlotRequest
        {
            PersonId = person.Id,
            ExaminationTypeId = allowed
        });

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<ReservationSlotDto>(ok.Value);
        Assert.Equal("BLOCKED", dto.Status);
        Assert.Equal(allowed, dto.ExaminationTypeId);
    }

    [Fact]
    public async Task DownloadDayPdf_ReturnsPdfWithReservationRows()
    {
        var hospitalId = SeedHospital();
        var examinationTypeId = SeedExaminationType("Consultation");
        var person = new Person { FirstName = "Eva", LastName = "Kralova", UID = "00000022", Gender = "F", CountryCode = "CZ", Active = true };
        _context.Persons.Add(person);
        _context.SaveChanges();
        SeedSlot(
            hospitalId, _base, _base.AddHours(1),
            status: SlotStatus.Reserved, personId: person.Id, examinationTypeId: examinationTypeId);
        var pending = SeedSlot(hospitalId, _base.AddHours(2), _base.AddHours(3), status: SlotStatus.Blocked);
        pending.PendingFirstName = "Anna";
        pending.PendingLastName = "Dvorakova";
        pending.PendingEmail = "anna@example.com";
        _context.SaveChanges();

        var result = await _controller.DownloadDayPdf(hospitalId, new DateTime(2026, 11, 3), "cs");

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.True(file.FileContents.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(file.FileContents, 0, 5));
    }

    [Fact]
    public async Task DownloadDayPdf_WithoutReservations_StillReturnsPdf()
    {
        var hospitalId = SeedHospital();

        var result = await _controller.DownloadDayPdf(hospitalId, new DateTime(2026, 11, 3), "cs");

        var file = Assert.IsType<FileContentResult>(result);
        Assert.True(file.FileContents.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(file.FileContents, 0, 5));
    }
}
