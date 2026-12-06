using DatabaseAPI.APIModels;
using DatabaseAPI.Data;
using DatabaseAPI.DatabaseModels;
using DatabaseAPI.Services;
using DatabaseAPI.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DatabaseAPI.Controllers;

/// <summary>
/// Read/booking surface for the public website. It is intentionally separate
/// from the staff reservation APIs: no actor headers are read, and responses
/// never contain patient, doctor or internal-note data. The shared
/// <c>X-Service-Key</c> middleware still protects the whole service, so only
/// the website's own backend can call these routes.
/// </summary>
[ApiController]
[Route("api/public")]
public class PublicReservationsController : ControllerBase
{
    private readonly DatabaseContext _context;
    private readonly IReservationSlotBookingService _bookingService;
    private readonly ILogger<PublicReservationsController> _logger;

    public PublicReservationsController(
        DatabaseContext context,
        IReservationSlotBookingService bookingService,
        ILogger<PublicReservationsController> logger)
    {
        _context = context;
        _bookingService = bookingService;
        _logger = logger;
    }

    [HttpGet("hospitals")]
    public async Task<ActionResult<List<PublicHospitalDto>>> GetHospitals()
    {
        try
        {
            var hospitals = await _context.Hospitals
                .AsNoTracking()
                .Where(hospital => hospital.Active == true)
                .OrderBy(hospital => hospital.Name)
                .Select(hospital => new PublicHospitalDto
                {
                    Id = hospital.Id,
                    Name = hospital.Name ?? string.Empty,
                    CompanyIco = hospital.CompanyIco,
                    CompanyName = hospital.CompanyName,
                    CountryScopeId = hospital.CountryScopeId,
                    PhoneNumber = hospital.ContactToObjects
                        .SelectMany(link => link.Contact.PhoneNumbers)
                        .Select(phone => phone.PhoneNumber)
                        .FirstOrDefault(),
                    Address = hospital.Address == null
                        ? null
                        : new PublicHospitalAddressDto
                        {
                            Street = hospital.Address.Street,
                            City = hospital.Address.City,
                            PostalCode = hospital.Address.PostalCode,
                            Country = hospital.Address.Country
                        }
                })
                .ToListAsync();

            return Ok(hospitals);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting public hospitals");
            return StatusCode(500, new { Error = "Error getting public hospitals" });
        }
    }

    [HttpGet("hospitals/{hospitalId}/examination-types")]
    public async Task<ActionResult<List<PublicExaminationTypeDto>>> GetExaminationTypes(
        int hospitalId,
        [FromQuery] string? language = "cs")
    {
        var hospitalExists = await _context.Hospitals
            .AsNoTracking()
            .AnyAsync(hospital => hospital.Id == hospitalId && hospital.Active == true);
        if (!hospitalExists)
        {
            return NotFound("Hospital not found");
        }

        return Ok(await LoadHospitalExaminationTypesAsync(hospitalId, language));
    }

    [HttpGet("hospitals/{hospitalId}/slots")]
    public async Task<ActionResult<List<PublicReservationSlotDto>>> GetSlots(
        int hospitalId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? language = "cs")
    {
        try
        {
            var hospital = await _context.Hospitals
                .AsNoTracking()
                .Where(entry => entry.Id == hospitalId && entry.Active == true)
                .Select(entry => new { entry.Id })
                .FirstOrDefaultAsync();
            if (hospital == null)
            {
                return NotFound("Hospital not found");
            }

            var nowUtc = DateTime.UtcNow;
            var fromUtc = SlotTime.AsUtc(from);
            var toUtc = SlotTime.AsUtc(to);

            var query = _context.ReservationSlots
                .AsNoTracking()
                .Where(slot =>
                    slot.HospitalId == hospitalId &&
                    slot.Status == SlotStatus.Available &&
                    slot.StartDateTime > nowUtc);

            if (fromUtc.HasValue)
                query = query.Where(slot => slot.StartDateTime >= fromUtc.Value);

            if (toUtc.HasValue)
                query = query.Where(slot => slot.EndDateTime <= toUtc.Value);

            var slots = await query
                .Include(slot => slot.AllowedExaminationTypes)
                    .ThenInclude(type => type.NameTranslation)
                .AsSplitQuery()
                .OrderBy(slot => slot.StartDateTime)
                .ToListAsync();

            var hospitalTypes = await LoadHospitalExaminationTypesAsync(hospitalId, language);

            var result = slots.Select(slot =>
            {
                var slotTypes = slot.AllowedExaminationTypes
                    .Where(type => type.IsActive)
                    .Select(type => new PublicExaminationTypeDto
                    {
                        Id = type.Id,
                        Name = TranslationSelector.Pick(type.NameTranslation, language) ?? $"#{type.Id}"
                    })
                    .OrderBy(type => type.Name)
                    .ToList();

                return new PublicReservationSlotDto
                {
                    Id = slot.Id,
                    HospitalId = slot.HospitalId,
                    Status = slot.Status.ToString().ToUpperInvariant(),
                    StartDateTime = SlotTime.AsUtc(slot.StartDateTime),
                    EndDateTime = SlotTime.AsUtc(slot.EndDateTime),
                    PublicNote = slot.PublicNote,
                    AllowsAnyExaminationType = slotTypes.Count == 0,
                    AllowedExaminationTypes = slotTypes.Count == 0
                        ? hospitalTypes.ToList()
                        : slotTypes
                };
            }).ToList();

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting public reservation slots");
            return StatusCode(500, new { Error = "Error getting public reservation slots" });
        }
    }

    [HttpPost("hospitals/{hospitalId}/slots/{slotId}/book")]
    public async Task<IActionResult> Book(
        int hospitalId,
        int slotId,
        [FromBody] PublicBookingRequest request,
        [FromQuery] string? language = "cs")
    {
        try
        {
            var hospital = await _context.Hospitals
                .AsNoTracking()
                .Where(entry => entry.Id == hospitalId && entry.Active == true)
                .Select(entry => new { entry.Id, entry.CountryScopeId })
                .FirstOrDefaultAsync();
            if (hospital == null)
            {
                return NotFound(new { error = "hospital_not_found" });
            }

            var outcome = await _bookingService.BookAsync(
                new BookingRequest(
                    slotId,
                    request.ExaminationTypeId,
                    PersonId: null,
                    new BookingPersonInput(
                        request.FirstName,
                        request.LastName,
                        request.Email,
                        request.PhoneNumber),
                    hospitalId),
                allowExistingPerson: false,
                // Public requests keep the contact on the slot; the Person
                // row is created only when staff confirms it.
                deferNewPerson: true,
                requireFuture: true,
                countryCode: CountryScopeMapper.ToCountryCode(hospital.CountryScopeId));

            return outcome.Kind switch
            {
                BookingOutcomeKind.Success => Ok(new PublicBookingResultDto
                {
                    SlotId = outcome.Slot!.Id,
                    Status = outcome.Slot.Status.ToString().ToUpperInvariant(),
                    StartDateTime = SlotTime.AsUtc(outcome.Slot.StartDateTime),
                    EndDateTime = SlotTime.AsUtc(outcome.Slot.EndDateTime),
                    ExaminationTypeId = outcome.Slot.ExaminationTypeId ?? request.ExaminationTypeId,
                    ExaminationTypeName = TranslationSelector.Pick(
                        outcome.Slot.ExaminationType?.NameTranslation, language)
                }),
                BookingOutcomeKind.SlotNotFound => NotFound(new { error = "slot_not_found" }),
                BookingOutcomeKind.NotAvailable or BookingOutcomeKind.Conflict =>
                    Conflict(new { error = "slot_unavailable" }),
                BookingOutcomeKind.TypeNotFound or BookingOutcomeKind.TypeNotAllowed =>
                    BadRequest(new { error = "examination_type_not_allowed" }),
                _ => BadRequest(new { error = "invalid_person" })
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error booking public reservation slot {SlotId}", slotId);
            return StatusCode(500, new { error = "booking_failed" });
        }
    }

    /// <summary>
    /// The centre's configured types, or every type when the centre has no
    /// explicit list yet (fresh installations, legacy data).
    /// </summary>
    private async Task<List<PublicExaminationTypeDto>> LoadHospitalExaminationTypesAsync(
        int hospitalId, string? language)
    {
        var configured = await _context.HospitalExaminationTypes
            .AsNoTracking()
            .Where(link => link.HospitalId == hospitalId && link.ExaminationType.IsActive)
            .Select(link => new
            {
                link.ExaminationTypeId,
                link.ExaminationType.NameTranslation
            })
            .ToListAsync();

        if (configured.Count > 0)
        {
            return configured
                .Select(entry => new PublicExaminationTypeDto
                {
                    Id = entry.ExaminationTypeId,
                    Name = TranslationSelector.Pick(entry.NameTranslation, language) ?? string.Empty
                })
                // Match the staff catalogue: a type without any name is not
                // offered to patients (it would render as "#id").
                .Where(type => !string.IsNullOrWhiteSpace(type.Name))
                .OrderBy(type => type.Name)
                .ToList();
        }

        var all = await _context.ExaminationTypes
            .AsNoTracking()
            .Where(type => type.IsActive)
            .Include(type => type.NameTranslation)
            .ToListAsync();

        return all
            .Select(type => new PublicExaminationTypeDto
            {
                Id = type.Id,
                Name = TranslationSelector.Pick(type.NameTranslation, language) ?? string.Empty
            })
            .Where(type => !string.IsNullOrWhiteSpace(type.Name))
            .OrderBy(type => type.Name)
            .ToList();
    }
}
