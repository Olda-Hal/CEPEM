using DatabaseAPI.APIModels;
using DatabaseAPI.Data;
using DatabaseAPI.DatabaseModels;
using DatabaseAPI.Services;
using DatabaseAPI.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DatabaseAPI.Controllers;

[ApiController]
[Route("api/reservations/slots")]
public class ReservationSlotsController : ControllerBase
{
    private readonly DatabaseContext _context;
    private readonly ILogger<ReservationSlotsController> _logger;
    private readonly IActorCountryContextService _actorCountryContextService;
    private readonly IEmployeeScopeService _employeeScopeService;
    private readonly IVisitService _visitService;
    private readonly IIntakeFormLinkService _intakeFormLinkService;
    private readonly IEmailService _emailService;
    private readonly ICommunicationTemplateService _templateService;
    private readonly IReservationSlotBookingService _bookingService;
    private readonly IReservationDayPdfService _pdfService;

    public ReservationSlotsController(
        DatabaseContext context,
        ILogger<ReservationSlotsController> logger,
        IActorCountryContextService actorCountryContextService,
        IEmployeeScopeService employeeScopeService,
        IVisitService visitService,
        IIntakeFormLinkService intakeFormLinkService,
        IEmailService emailService,
        ICommunicationTemplateService templateService,
        IReservationSlotBookingService bookingService,
        IReservationDayPdfService pdfService)
    {
        _context = context;
        _logger = logger;
        _actorCountryContextService = actorCountryContextService;
        _employeeScopeService = employeeScopeService;
        _visitService = visitService;
        _intakeFormLinkService = intakeFormLinkService;
        _emailService = emailService;
        _templateService = templateService;
        _bookingService = bookingService;
        _pdfService = pdfService;
    }

    private sealed record ReservationCommunication(
        int SlotId,
        int PersonId,
        string? PatientName,
        int HospitalId,
        string CountryCode,
        DateTime StartDateTime,
        int? DoctorId);

    private ReservationCommunication? CaptureCommunication(ReservationSlot slot) =>
        slot.PersonId.HasValue
            ? new ReservationCommunication(
                slot.Id,
                slot.PersonId.Value,
                slot.Person is null ? null : $"{slot.Person.FirstName} {slot.Person.LastName}".Trim(),
                slot.HospitalId,
                slot.CountryCode,
                slot.StartDateTime,
                slot.DoctorId)
            : null;

    private async Task SendReservationCommunicationAsync(
        ReservationCommunication communication, string code, string kind)
    {
        try
        {
            var email = await _context.ContactToObjects
                .Where(link => link.ObjectType == ContactObjectType.Person &&
                               (link.PersonId == communication.PersonId ||
                                link.ObjectId == communication.PersonId))
                .Join(_context.ContactEmails,
                    link => link.ContactId,
                    entry => entry.ContactId,
                    (_, entry) => entry.Email)
                .FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }

            var hospital = await _context.Hospitals
                .Where(entry => entry.Id == communication.HospitalId)
                .Select(entry => new { entry.Name, entry.CountryScopeId })
                .FirstOrDefaultAsync();

            var language = CommunicationLanguages.FromCountry(communication.CountryCode);
            var template = await _templateService.ResolveAsync(
                code,
                CommunicationChannels.Email,
                language,
                communication.HospitalId,
                hospital?.CountryScopeId);
            if (template == null)
            {
                return;
            }

            var patientName = communication.PatientName ??
                await _context.Persons
                    .Where(person => person.Id == communication.PersonId)
                    .Select(person => (person.FirstName + " " + person.LastName).Trim())
                    .FirstOrDefaultAsync();
            var doctorName = communication.DoctorId.HasValue
                ? await _context.Employees
                    .Where(employee => employee.Id == communication.DoctorId.Value)
                    .Select(employee => (employee.Person.FirstName + " " + employee.Person.LastName).Trim())
                    .FirstOrDefaultAsync()
                : null;

            // Templates show the patient's local wall-clock time; slot times
            // are stored in UTC.
            var localStart = SlotTime.ToLocal(communication.StartDateTime, communication.CountryCode);

            var body = _templateService.Render(template.Body, new Dictionary<string, string?>
            {
                ["patientName"] = patientName,
                ["date"] = localStart.ToString("dd.MM.yyyy"),
                ["time"] = localStart.ToString("HH:mm"),
                ["clinic"] = hospital?.Name,
                ["doctor"] = doctorName
            });

            await _emailService.SendTemplatedAsync(
                email,
                string.IsNullOrWhiteSpace(template.Subject) ? "CEPEM" : template.Subject,
                body,
                kind,
                new EmailLogContext(kind, communication.PersonId, patientName, communication.SlotId));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Could not send reservation communication {Code} for slot {SlotId}",
                code, communication.SlotId);
        }
    }

    /// <summary>
    /// Center Admin may manage slots only for their own centers; Country Admin
    /// for every center in an administered country; SysAdmin/Admin for all.
    /// </summary>
    private async Task<bool> CanAccessHospitalAsync(int hospitalId)
    {
        var actor = await _employeeScopeService.GetActorScopeAsync();
        if (actor.HasFullAccess)
        {
            return true;
        }

        if (actor.IsCenterAdmin && actor.HospitalIds.Contains(hospitalId))
        {
            return true;
        }

        if (actor.IsCountryAdmin)
        {
            var countryScopeId = await _context.Hospitals
                .Where(h => h.Id == hospitalId)
                .Select(h => (int?)h.CountryScopeId)
                .FirstOrDefaultAsync();

            return countryScopeId.HasValue &&
                actor.AdministeredCountryScopeIds.Contains(countryScopeId.Value);
        }

        return false;
    }

    [HttpGet("hospital/{hospitalId}")]
    public async Task<ActionResult<List<ReservationSlotDto>>> GetByHospital(
        int hospitalId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? status,
        [FromQuery] string? language = "en")
    {
        try
        {
            if (!await CanAccessHospitalAsync(hospitalId))
            {
                return StatusCode(403, "K tomuto centru nemáte přístup.");
            }

            var fromUtc = SlotTime.AsUtc(from);
            var toUtc = SlotTime.AsUtc(to);

            IQueryable<ReservationSlot> query = _context.ReservationSlots
                .AsNoTracking()
                .Where(slot => slot.HospitalId == hospitalId)
                .IncludeSlotDetails()
                .AsSplitQuery();

            if (fromUtc.HasValue)
                query = query.Where(slot => slot.StartDateTime >= fromUtc.Value);

            if (toUtc.HasValue)
                query = query.Where(slot => slot.EndDateTime <= toUtc.Value);

            if (!string.IsNullOrWhiteSpace(status))
            {
                var statusFilter = ParseSlotStatus(status);
                query = query.Where(slot => slot.Status == statusFilter);
            }

            var slots = await query
                .OrderBy(slot => slot.StartDateTime)
                .ToListAsync();

            return Ok(slots.Select(slot => MapToDto(slot, language)).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting reservation slots");
            return StatusCode(500, new { Error = "Error getting reservation slots", Details = ex.Message });
        }
    }

    /// <summary>
    /// Day list for staff: confirmed and waiting reservations as a PDF.
    /// </summary>
    [HttpGet("hospital/{hospitalId}/day-pdf")]
    public async Task<IActionResult> DownloadDayPdf(
        int hospitalId,
        [FromQuery] DateTime? date,
        [FromQuery] string? language = "cs")
    {
        try
        {
            if (!await CanAccessHospitalAsync(hospitalId))
                return StatusCode(403, "K tomuto centru nemáte přístup.");

            var hospital = await _context.Hospitals
                .AsNoTracking()
                .Where(h => h.Id == hospitalId)
                .Select(h => new { h.Name, h.CountryScopeId })
                .FirstOrDefaultAsync();
            if (hospital == null)
                return NotFound("Hospital not found");

            var countryCode = CountryScopeMapper.ToCountryCode(hospital.CountryScopeId)
                ?? ReservationSlot.DefaultCountryCode;
            var localNow = SlotTime.ToLocal(DateTime.UtcNow, countryCode);
            var day = DateOnly.FromDateTime(date ?? localNow);
            var dayStart = SlotTime.LocalDayStartUtc(day, countryCode);
            var dayEnd = SlotTime.LocalDayEndUtc(day, countryCode);

            var slots = await _context.ReservationSlots
                .AsNoTracking()
                .Where(slot =>
                    slot.HospitalId == hospitalId &&
                    (slot.Status == SlotStatus.Blocked || slot.Status == SlotStatus.Reserved) &&
                    slot.StartDateTime >= dayStart &&
                    slot.StartDateTime < dayEnd)
                .IncludeSlotDetails()
                .AsSplitQuery()
                .OrderBy(slot => slot.StartDateTime)
                .ToListAsync();

            var personIds = slots
                .Where(slot => slot.PersonId.HasValue)
                .Select(slot => slot.PersonId!.Value)
                .Distinct()
                .ToList();

            var contacts = personIds.Count == 0
                ? new Dictionary<int, (string? Email, string? Phone)>()
                : (await _context.ContactToObjects
                    .AsNoTracking()
                    .Where(link =>
                        link.ObjectType == ContactObjectType.Person &&
                        link.PersonId != null &&
                        personIds.Contains(link.PersonId.Value))
                    .Select(link => new
                    {
                        PersonId = link.PersonId!.Value,
                        Emails = link.Contact.Emails.Select(email => email.Email).ToList(),
                        Phones = link.Contact.PhoneNumbers.Select(phone => phone.PhoneNumber).ToList()
                    })
                    .ToListAsync())
                    .GroupBy(entry => entry.PersonId)
                    .ToDictionary(
                        group => group.Key,
                        group => (
                            Email: group.SelectMany(entry => entry.Emails).FirstOrDefault(),
                            Phone: group.SelectMany(entry => entry.Phones).FirstOrDefault()));

            var rows = slots.Select(slot =>
            {
                var localStart = SlotTime.ToLocal(slot.StartDateTime, countryCode);
                var localEnd = SlotTime.ToLocal(slot.EndDateTime, countryCode);
                var patientName = slot.Person is not null
                    ? $"{slot.Person.FirstName} {slot.Person.LastName}".Trim()
                    : $"{slot.PendingFirstName} {slot.PendingLastName}".Trim();

                string? email = slot.PendingEmail;
                string? phone = slot.PendingPhoneNumber;
                if (slot.PersonId.HasValue &&
                    contacts.TryGetValue(slot.PersonId.Value, out var contact))
                {
                    email ??= contact.Email;
                    phone ??= contact.Phone;
                }

                var contactText = string.Join(
                    " · ",
                    new[] { email, phone }.Where(value => !string.IsNullOrWhiteSpace(value)));

                return new ReservationDayPdfRow(
                    $"{localStart:HH:mm}–{localEnd:HH:mm}",
                    patientName,
                    contactText,
                    TranslationSelector.Pick(slot.ExaminationType?.NameTranslation, language) ?? "-",
                    slot.Doctor?.Person is { } doctor
                        ? $"{doctor.FirstName} {doctor.LastName}".Trim()
                        : "-",
                    slot.Status == SlotStatus.Reserved,
                    slot.InternalNote ?? slot.PublicNote ?? string.Empty);
            }).ToList();

            var pdf = _pdfService.Render(
                hospital.Name ?? $"#{hospitalId}", day, rows, language);

            return File(pdf, "application/pdf", $"rezervace-{day:yyyy-MM-dd}.pdf");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating reservation day PDF");
            return StatusCode(500, new { Error = "Error generating reservation day PDF" });
        }
    }

    [HttpPost]
    public async Task<ActionResult<List<ReservationSlotDto>>> CreateSlots([FromBody] CreateReservationSlotsRequest request)
    {
        try
        {
            var actorCountryCode = await _actorCountryContextService.GetActorCountryCodeAsync();
            if (request.HospitalId <= 0)
                return BadRequest("HospitalId is required");

            if (!await CanAccessHospitalAsync(request.HospitalId))
            {
                return StatusCode(403, "Do tohoto centra nemáte oprávnění zadávat sloty.");
            }

            if (request.Slots == null || request.Slots.Count == 0)
                return BadRequest("At least one slot must be provided");

            var hospitalExists = await _context.Hospitals.AnyAsync(h => h.Id == request.HospitalId && h.Active == true);
            if (!hospitalExists)
                return NotFound("Hospital not found");

            var createdSlots = new List<ReservationSlot>();
            var pendingSlots = new List<(DateTime StartDateTime, DateTime EndDateTime)>();

            // Serializable transaction: the overlap checks below use plain
            // SELECTs, which only lock under SERIALIZABLE isolation. Without
            // this, two concurrent requests could both pass the check and
            // double-book the same time range.
            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            foreach (var slotRequest in request.Slots)
            {
                var startUtc = SlotTime.AsUtc(slotRequest.StartDateTime);
                var endUtc = SlotTime.AsUtc(slotRequest.EndDateTime);

                if (startUtc >= endUtc)
                    return BadRequest("Start time must be before end time");

                var status = ParseSlotStatus(slotRequest.Status);
                if (status is SlotStatus.Blocked or SlotStatus.Reserved)
                    return BadRequest("New slots can only be created as available or unavailable");

                var allowedTypes = await ResolveAllowedExaminationTypesAsync(
                    request.HospitalId,
                    slotRequest.AllowedExaminationTypeIds ?? request.AllowedExaminationTypeIds);
                if (allowedTypes.Error != null)
                    return BadRequest(allowedTypes.Error);

                var conflict = await _context.ReservationSlots.AnyAsync(slot =>
                    slot.HospitalId == request.HospitalId &&
                    slot.Status != SlotStatus.Unavailable &&
                    slot.StartDateTime < endUtc &&
                    slot.EndDateTime > startUtc);

                var pendingConflict = pendingSlots.Any(slot =>
                    slot.StartDateTime < endUtc &&
                    slot.EndDateTime > startUtc);

                if (conflict || pendingConflict)
                    return BadRequest("Time slot overlaps with an existing slot");

                var slot = new ReservationSlot
                {
                    HospitalId = request.HospitalId,
                    StartDateTime = startUtc,
                    EndDateTime = endUtc,
                    PublicNote = slotRequest.PublicNote,
                    InternalNote = slotRequest.InternalNote,
                    CountryCode = actorCountryCode,
                    Status = status,
                    AllowedExaminationTypes = allowedTypes.Types.ToList()
                };

                _context.ReservationSlots.Add(slot);
                createdSlots.Add(slot);
                pendingSlots.Add((startUtc, endUtc));
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            var createdIds = createdSlots.Select(slot => slot.Id).ToList();
            var savedSlots = await _context.ReservationSlots
                .AsNoTracking()
                .Where(slot => createdIds.Contains(slot.Id))
                .IncludeSlotDetails()
                .AsSplitQuery()
                .OrderBy(slot => slot.StartDateTime)
                .ToListAsync();

            return Ok(savedSlots.Select(slot => MapToDto(slot, request.Language)).ToList());
        }
        catch (MySqlConnector.MySqlException ex) when (ex.ErrorCode == MySqlConnector.MySqlErrorCode.LockDeadlock || ex.ErrorCode == MySqlConnector.MySqlErrorCode.LockWaitTimeout)
        {
            // Concurrent slot creation - the other transaction won the race
            _logger.LogWarning("Slot creation conflict (deadlock/timeout): {Message}", ex.Message);
            return Conflict(new { Error = "Time slot overlaps with an existing slot" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating reservation slots");
            return StatusCode(500, new { Error = "Error creating reservation slots", Details = ex.Message });
        }
    }

    [HttpPost("hospital/{hospitalId}/copy-day")]
    public async Task<ActionResult<List<ReservationSlotDto>>> CopyDaySlots(int hospitalId, [FromBody] CopyReservationSlotsDayRequest request)
    {
        try
        {
            if (!await CanAccessHospitalAsync(hospitalId))
            {
                return StatusCode(403, "K tomuto centru nemáte přístup.");
            }

            var actorCountryCode = await _actorCountryContextService.GetActorCountryCodeAsync();
            var sourceDate = DateOnly.FromDateTime(request.SourceDate);
            var targetDate = DateOnly.FromDateTime(request.TargetDate);

            if (sourceDate == targetDate)
                return BadRequest("Source day and target day must be different");

            var hospitalScopeId = await _context.Hospitals
                .Where(h => h.Id == hospitalId && h.Active == true)
                .Select(h => (int?)h.CountryScopeId)
                .FirstOrDefaultAsync();
            if (!hospitalScopeId.HasValue)
                return NotFound("Hospital not found");

            // Day windows are calendar days at the centre, not UTC days.
            var countryCode = CountryScopeMapper.ToCountryCode(hospitalScopeId.Value) ?? actorCountryCode;
            var sourceDayStart = SlotTime.LocalDayStartUtc(sourceDate, countryCode);
            var sourceDayEnd = SlotTime.LocalDayEndUtc(sourceDate, countryCode);
            var targetDayStart = SlotTime.LocalDayStartUtc(targetDate, countryCode);
            var targetDayEnd = SlotTime.LocalDayEndUtc(targetDate, countryCode);

            var sourceSlots = await _context.ReservationSlots
                .Where(slot =>
                    slot.HospitalId == hospitalId &&
                    slot.StartDateTime >= sourceDayStart &&
                    slot.StartDateTime < sourceDayEnd)
                .Include(slot => slot.AllowedExaminationTypes)
                .OrderBy(slot => slot.StartDateTime)
                .AsSplitQuery()
                .ToListAsync();

            if (sourceSlots.Count == 0)
                return NotFound("No reservation slots found for source day");

            var targetDayHasSlots = await _context.ReservationSlots.AnyAsync(slot =>
                slot.HospitalId == hospitalId &&
                slot.StartDateTime >= targetDayStart &&
                slot.StartDateTime < targetDayEnd);

            if (targetDayHasSlots)
                return BadRequest("Target day already contains reservation slots");

            var dayDifference = targetDate.DayNumber - sourceDate.DayNumber;
            var copiedSlots = new List<ReservationSlot>();

            foreach (var sourceSlot in sourceSlots)
            {
                // Shift the local wall clock (not the UTC instant) so copied
                // slots keep their time across DST transitions.
                var sourceLocalStart = SlotTime.ToLocal(sourceSlot.StartDateTime, countryCode);
                var targetLocalStart = sourceLocalStart.AddDays(dayDifference);
                var targetStartUtc = SlotTime.LocalToUtc(targetLocalStart, countryCode);
                var duration = sourceSlot.EndDateTime - sourceSlot.StartDateTime;

                var copiedSlot = new ReservationSlot
                {
                    HospitalId = hospitalId,
                    StartDateTime = targetStartUtc,
                    EndDateTime = targetStartUtc.Add(duration),
                    PublicNote = sourceSlot.PublicNote,
                    InternalNote = sourceSlot.InternalNote,
                    CountryCode = actorCountryCode,
                    Status = ResolveCopiedStatus(sourceSlot.Status, request.PreserveStatus),
                    AllowedExaminationTypes = sourceSlot.AllowedExaminationTypes
                        .Where(type => type.IsActive)
                        .ToList()
                };

                copiedSlots.Add(copiedSlot);
            }

            _context.ReservationSlots.AddRange(copiedSlots);
            await _context.SaveChangesAsync();

            var copiedSlotIds = copiedSlots.Select(slot => slot.Id).ToList();
            var createdSlots = await _context.ReservationSlots
                .AsNoTracking()
                .Where(slot => copiedSlotIds.Contains(slot.Id))
                .IncludeSlotDetails()
                .AsSplitQuery()
                .OrderBy(slot => slot.StartDateTime)
                .ToListAsync();

            return Ok(createdSlots.Select(slot => MapToDto(slot, request.Language)).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error copying reservation slots");
            return StatusCode(500, new { Error = "Error copying reservation slots", Details = ex.Message });
        }
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<ReservationSlotDto>> UpdateSlot(int id, [FromBody] UpdateReservationSlotRequest request)
    {
        try
        {
            var slot = await _context.ReservationSlots
                .IncludeSlotDetails()
                .FirstOrDefaultAsync(s => s.Id == id);

            if (slot == null)
                return NotFound("Reservation slot not found");

            if (!await CanAccessHospitalAsync(slot.HospitalId))
                return StatusCode(403, "K tomuto slotu nemáte přístup.");

            var newStart = SlotTime.AsUtc(request.StartDateTime) ?? SlotTime.AsUtc(slot.StartDateTime);
            var newEnd = SlotTime.AsUtc(request.EndDateTime) ?? SlotTime.AsUtc(slot.EndDateTime);
            if (newStart >= newEnd)
                return BadRequest("Start time must be before end time");

            var newStatus = !string.IsNullOrWhiteSpace(request.Status)
                ? ParseSlotStatus(request.Status)
                : slot.Status;

            if (newStatus == SlotStatus.Blocked &&
                !slot.PersonId.HasValue &&
                !HasPendingContact(slot))
                return BadRequest("Blocked slot requires a booked person");

            if (newStatus == SlotStatus.Reserved && (!slot.PersonId.HasValue || !slot.DoctorId.HasValue))
                return BadRequest("Reserved slot requires a booked person and a doctor");

            // Serializable transaction: the overlap check below is a plain
            // SELECT and only protects against concurrent edits under
            // SERIALIZABLE isolation (same rationale as CreateSlots).
            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var timesChanged = newStart != slot.StartDateTime || newEnd != slot.EndDateTime;
            // Only re-check collisions when the edit can introduce one: a
            // note-only edit of legacy data must not fail.
            var shouldCheckOverlap = timesChanged ||
                (slot.Status == SlotStatus.Unavailable && newStatus != SlotStatus.Unavailable);

            if (newStatus != SlotStatus.Unavailable && shouldCheckOverlap)
            {
                var overlaps = await _context.ReservationSlots.AnyAsync(other =>
                    other.Id != slot.Id &&
                    other.HospitalId == slot.HospitalId &&
                    other.Status != SlotStatus.Unavailable &&
                    other.StartDateTime < newEnd &&
                    other.EndDateTime > newStart);

                if (overlaps)
                    return BadRequest("Time slot overlaps with an existing slot");
            }

            slot.StartDateTime = newStart;
            slot.EndDateTime = newEnd;
            slot.Status = newStatus;

            if (request.PublicNote != null)
                slot.PublicNote = string.IsNullOrWhiteSpace(request.PublicNote) ? null : request.PublicNote.Trim();

            if (request.InternalNote != null)
                slot.InternalNote = string.IsNullOrWhiteSpace(request.InternalNote) ? null : request.InternalNote.Trim();

            if (request.AllowedExaminationTypeIds != null)
            {
                var allowedTypes = await ResolveAllowedExaminationTypesAsync(
                    slot.HospitalId, request.AllowedExaminationTypeIds);
                if (allowedTypes.Error != null)
                    return BadRequest(allowedTypes.Error);

                slot.AllowedExaminationTypes.Clear();
                foreach (var type in allowedTypes.Types)
                {
                    slot.AllowedExaminationTypes.Add(type);
                }
            }

            var cancellation = newStatus == SlotStatus.Available ? CaptureCommunication(slot) : null;

            if (newStatus is SlotStatus.Available or SlotStatus.Unavailable)
            {
                // Same semantics as release: a free/blocked-out slot no longer
                // carries a booking, doctor or examination type.
                slot.DoctorId = null;
                slot.PersonId = null;
                slot.ExaminationTypeId = null;
                ClearPendingBooking(slot);
            }

            if (timesChanged || newStatus is SlotStatus.Available or SlotStatus.Unavailable)
            {
                slot.IntakeReminderSentAtUtc = null;
            }

            slot.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            if (timesChanged || newStatus == SlotStatus.Available)
            {
                await RevokeSlotIntakeLinksAsync(slot.Id);
            }

            if (cancellation != null)
            {
                await SendReservationCommunicationAsync(
                    cancellation,
                    CommunicationTemplateCodes.ReservationCancelled,
                    EmailLogKinds.ReservationCancelled);
            }

            if (newStatus == SlotStatus.Reserved)
            {
                try
                {
                    await _visitService.EnsureVisitForReservationSlotAsync(
                        slot, _actorCountryContextService.GetActorEmployeeId());
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not create visit for reserved slot {SlotId}", slot.Id);
                }
            }

            return Ok(MapToDto(slot, request.Language));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating reservation slot");
            return StatusCode(500, new { Error = "Error updating reservation slot", Details = ex.Message });
        }
    }

    [HttpPost("{id}/release")]
    public async Task<ActionResult<ReservationSlotDto>> ReleaseSlot(int id)
    {
        try
        {
            var slot = await _context.ReservationSlots
                .IncludeSlotDetails()
                .FirstOrDefaultAsync(s => s.Id == id);

            if (slot == null)
                return NotFound("Reservation slot not found");

            if (!await CanAccessHospitalAsync(slot.HospitalId))
                return StatusCode(403, "K tomuto slotu nemáte přístup.");

            if (slot.Status != SlotStatus.Blocked &&
                slot.Status != SlotStatus.Reserved)
            {
                return BadRequest("Only blocked or reserved slots can be released");
            }

            var communication = CaptureCommunication(slot);
            slot.DoctorId = null;
            slot.PersonId = null;
            slot.ExaminationTypeId = null;
            slot.Status = SlotStatus.Available;
            ClearPendingBooking(slot);
            slot.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await RevokeSlotIntakeLinksAsync(slot.Id);

            if (communication != null)
            {
                await SendReservationCommunicationAsync(
                    communication,
                    CommunicationTemplateCodes.ReservationCancelled,
                    EmailLogKinds.ReservationCancelled);
            }

            return Ok(MapToDto(slot));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error releasing reservation slot");
            return StatusCode(500, new { Error = "Error releasing reservation slot", Details = ex.Message });
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteSlot(int id)
    {
        try
        {
            var slot = await _context.ReservationSlots
                .IncludeSlotDetails()
                .FirstOrDefaultAsync(s => s.Id == id);

            if (slot == null)
                return NotFound("Reservation slot not found");

            if (!await CanAccessHospitalAsync(slot.HospitalId))
                return StatusCode(403, "K tomuto slotu nemáte přístup.");

            var communication = CaptureCommunication(slot);
            await RevokeSlotIntakeLinksAsync(slot.Id);
            _context.ReservationSlots.Remove(slot);
            await _context.SaveChangesAsync();

            if (communication != null)
            {
                await SendReservationCommunicationAsync(
                    communication,
                    CommunicationTemplateCodes.ReservationCancelled,
                    EmailLogKinds.ReservationCancelled);
            }

            return NoContent();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting reservation slot");
            return StatusCode(500, new { Error = "Error deleting reservation slot", Details = ex.Message });
        }
    }

    [HttpPost("{id}/block")]
    public async Task<ActionResult<ReservationSlotDto>> BlockSlot(int id, [FromBody] BlockReservationSlotRequest request)
    {
        try
        {
            var hospitalId = await _context.ReservationSlots
                .AsNoTracking()
                .Where(s => s.Id == id)
                .Select(s => (int?)s.HospitalId)
                .FirstOrDefaultAsync();

            if (!hospitalId.HasValue)
                return NotFound("Reservation slot not found");

            if (!await CanAccessHospitalAsync(hospitalId.Value))
                return StatusCode(403, "K tomuto slotu nemáte přístup.");

            var person = request.NewPerson == null
                ? null
                : new BookingPersonInput(
                    request.NewPerson.FirstName,
                    request.NewPerson.LastName,
                    request.NewPerson.Email,
                    request.NewPerson.PhoneNumber);

            var outcome = await _bookingService.BookAsync(
                new BookingRequest(id, request.ExaminationTypeId, request.PersonId, person),
                allowExistingPerson: true,
                deferNewPerson: false,
                requireFuture: false,
                countryCode: await _actorCountryContextService.GetActorCountryCodeAsync());

            ActionResult<ReservationSlotDto> result = outcome.Kind switch
            {
                BookingOutcomeKind.Success => Ok(MapToDto(outcome.Slot!, request.Language)),
                BookingOutcomeKind.SlotNotFound => NotFound("Reservation slot not found"),
                BookingOutcomeKind.NotAvailable => BadRequest("Only available slots can be blocked"),
                BookingOutcomeKind.TypeNotFound => NotFound("Examination type not found"),
                BookingOutcomeKind.TypeNotAllowed => BadRequest("Vybrané vyšetření není pro tento slot povoleno."),
                BookingOutcomeKind.PersonRequired => BadRequest("personId is required when newPerson is not provided"),
                BookingOutcomeKind.PersonNotFound => NotFound("Person not found"),
                BookingOutcomeKind.InvalidPerson => BadRequest("New person first name and last name are required"),
                _ => Conflict(outcome.Error ?? "Slot was just booked by someone else")
            };

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error blocking reservation slot");
            return StatusCode(500, new { Error = "Error blocking reservation slot", Details = ex.Message });
        }
    }

    [HttpPost("{id}/confirm")]
    public async Task<ActionResult<ReservationSlotDto>> ConfirmSlot(int id, [FromBody] ConfirmReservationSlotRequest request)
    {
        try
        {
            var slot = await _context.ReservationSlots
                .IncludeSlotDetails()
                .FirstOrDefaultAsync(s => s.Id == id);

            if (slot == null)
                return NotFound("Reservation slot not found");

            if (!await CanAccessHospitalAsync(slot.HospitalId))
                return StatusCode(403, "K tomuto slotu nemáte přístup.");

            if (slot.Status != SlotStatus.Blocked)
                return BadRequest("Only blocked slots can be confirmed");

            var doctorExists = await _context.Employees.AnyAsync(e => e.Id == request.DoctorId);
            if (!doctorExists)
                return NotFound("Doctor not found");

            // A public request carries only the contact details; the person
            // record (or the match to an existing patient) is created now.
            if (!slot.PersonId.HasValue)
            {
                var materialized = await _bookingService.MaterializePendingPersonAsync(slot);
                if (materialized.Error != null)
                    return BadRequest(materialized.Error);
            }

            var communication = CaptureCommunication(slot);
            slot.DoctorId = request.DoctorId;
            slot.Status = SlotStatus.Reserved;
            slot.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            // Convert the confirmed reservation into a visit when the person
            // already has a patient record. New patients get their visit when
            // the intake form is submitted (the slot keeps the appointment).
            try
            {
                var createdBy = _actorCountryContextService.GetActorEmployeeId();
                await _visitService.EnsureVisitForReservationSlotAsync(slot, createdBy);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not create visit for confirmed slot {SlotId}", slot.Id);
            }

            if (communication != null)
            {
                await SendReservationCommunicationAsync(
                    communication with { DoctorId = request.DoctorId },
                    CommunicationTemplateCodes.ReservationConfirmed,
                    EmailLogKinds.ReservationConfirmed);
            }

            return Ok(MapToDto(slot));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error confirming reservation slot");
            return StatusCode(500, new { Error = "Error confirming reservation slot", Details = ex.Message });
        }
    }

    [HttpPost("{id}/reject")]
    public async Task<ActionResult<ReservationSlotDto>> RejectSlot(int id)
    {
        try
        {
            var slot = await _context.ReservationSlots
                .IncludeSlotDetails()
                .FirstOrDefaultAsync(s => s.Id == id);

            if (slot == null)
                return NotFound("Reservation slot not found");

            if (!await CanAccessHospitalAsync(slot.HospitalId))
                return StatusCode(403, "K tomuto slotu nemáte přístup.");

            if (slot.Status != SlotStatus.Blocked)
                return BadRequest("Only blocked slots can be rejected");

            var communication = CaptureCommunication(slot);
            slot.DoctorId = null;
            slot.PersonId = null;
            slot.ExaminationTypeId = null;
            slot.Status = SlotStatus.Available;
            ClearPendingBooking(slot);
            slot.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await RevokeSlotIntakeLinksAsync(slot.Id);

            if (communication != null)
            {
                await SendReservationCommunicationAsync(
                    communication,
                    CommunicationTemplateCodes.ReservationCancelled,
                    EmailLogKinds.ReservationCancelled);
            }

            return Ok(MapToDto(slot));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error rejecting reservation slot");
            return StatusCode(500, new { Error = "Error rejecting reservation slot", Details = ex.Message });
        }
    }

    /// <summary>
    /// Creates a public intake-form link for a booked slot. Used for the
    /// on-site tablet flow, including people who have no patient record yet.
    /// </summary>
    [HttpPost("{id}/intake-link")]
    public async Task<ActionResult<IntakeFormLinkDto>> CreateIntakeLink(int id)
    {
        var slot = await _context.ReservationSlots
            .FirstOrDefaultAsync(s => s.Id == id);
        if (slot == null)
        {
            return NotFound("Reservation slot not found");
        }

        if (!await CanAccessHospitalAsync(slot.HospitalId))
        {
            return StatusCode(403, "K tomuto slotu nemáte přístup.");
        }

        if (!slot.PersonId.HasValue)
        {
            return BadRequest("The slot has no booked person");
        }

        var now = DateTime.UtcNow;
        var expiresAt = slot.StartDateTime > now.AddHours(2)
            ? slot.StartDateTime
            : now.AddHours(24);

        var created = await _intakeFormLinkService.CreateLinkForReservationSlotAsync(
            slot.PersonId.Value, slot.Id, expiresAt);
        if (created == null)
        {
            return BadRequest("Could not create an intake form link");
        }

        var (link, rawToken) = created.Value;
        return Ok(new IntakeFormLinkDto
        {
            LinkId = link.Id,
            Token = rawToken,
            IntakePath = $"/intake/{rawToken}",
            ExpiresAtUtc = link.ExpiresAtUtc,
            PersonId = link.PersonId,
            PersonName = string.Empty,
            ReservationId = null
        });
    }

    /// <summary>Invalidate all intake-form links bound to a slot that no longer holds a reservation.</summary>
    private async Task RevokeSlotIntakeLinksAsync(int slotId)
    {
        var links = await _context.IntakeFormLinks
            .Where(link => link.ReservationSlotId == slotId && link.RevokedAtUtc == null)
            .ToListAsync();

        if (links.Count == 0)
        {
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var link in links)
        {
            link.RevokedAtUtc = now;
        }

        await _context.SaveChangesAsync();
    }

    private static bool HasPendingContact(ReservationSlot slot) =>
        !string.IsNullOrWhiteSpace(slot.PendingFirstName) ||
        !string.IsNullOrWhiteSpace(slot.PendingLastName);

    private static void ClearPendingBooking(ReservationSlot slot)
    {
        slot.PendingFirstName = null;
        slot.PendingLastName = null;
        slot.PendingEmail = null;
        slot.PendingPhoneNumber = null;
    }

    private static ReservationSlotDto MapToDto(ReservationSlot slot, string? language = null)
    {
        var pendingName = $"{slot.PendingFirstName} {slot.PendingLastName}".Trim();
        var activeAllowedTypes = slot.AllowedExaminationTypes
            .Where(type => type.IsActive)
            .ToList();

        return new ReservationSlotDto
        {
            Id = slot.Id,
            HospitalId = slot.HospitalId,
            HospitalName = slot.Hospital?.Name,
            DoctorId = slot.DoctorId,
            DoctorName = !string.IsNullOrEmpty(slot.Doctor?.Person?.FirstName) && !string.IsNullOrEmpty(slot.Doctor?.Person?.LastName)
                ? $"{slot.Doctor.Person.FirstName} {slot.Doctor.Person.LastName}".Trim()
                : null,
            PersonId = slot.PersonId,
            PersonName = !string.IsNullOrEmpty(slot.Person?.FirstName) && !string.IsNullOrEmpty(slot.Person?.LastName)
                ? $"{slot.Person.FirstName} {slot.Person.LastName}".Trim()
                : null,
            PendingPersonName = string.IsNullOrWhiteSpace(pendingName) ? null : pendingName,
            PendingPersonEmail = slot.PendingEmail,
            PendingPersonPhoneNumber = slot.PendingPhoneNumber,
            HasPendingPerson = !slot.PersonId.HasValue && !string.IsNullOrWhiteSpace(pendingName),
            ExaminationTypeId = slot.ExaminationTypeId,
            ExaminationTypeName = TranslationSelector.Pick(slot.ExaminationType?.NameTranslation, language),
            AllowedExaminationTypes = activeAllowedTypes
                .Select(type => new ExaminationTypeOptionDto
                {
                    Id = type.Id,
                    Name = TranslationSelector.Pick(type.NameTranslation, language) ?? $"#{type.Id}"
                })
                .OrderBy(type => type.Name)
                .ToList(),
            AllowsAnyExaminationType = activeAllowedTypes.Count == 0,
            StartDateTime = SlotTime.AsUtc(slot.StartDateTime),
            EndDateTime = SlotTime.AsUtc(slot.EndDateTime),
            PublicNote = slot.PublicNote,
            InternalNote = slot.InternalNote,
            Status = slot.Status.ToString().ToUpperInvariant(),
            CreatedAt = SlotTime.AsUtc(slot.CreatedAt),
            UpdatedAt = SlotTime.AsUtc(slot.UpdatedAt)
        };
    }

    private static SlotStatus ResolveCopiedStatus(SlotStatus sourceStatus, bool preserveStatus)
    {
        if (preserveStatus && sourceStatus != SlotStatus.Blocked && sourceStatus != SlotStatus.Reserved)
        {
            return sourceStatus;
        }

        if (sourceStatus == SlotStatus.Unavailable)
        {
            return SlotStatus.Unavailable;
        }

        return SlotStatus.Available;
    }

    /// <summary>
    /// Parses a client-supplied status string; unknown values fall back to Available.
    /// </summary>
    private static SlotStatus ParseSlotStatus(string? status)
    {
        return status?.Trim().ToUpperInvariant() switch
        {
            "BLOCKED" => SlotStatus.Blocked,
            "RESERVED" => SlotStatus.Reserved,
            "UNAVAILABLE" => SlotStatus.Unavailable,
            _ => SlotStatus.Available
        };
    }

    private sealed record AllowedTypesResult(IReadOnlyList<ExaminationType> Types, string? Error);

    /// <summary>
    /// Loads and validates the examination types a slot may offer. An empty
    /// selection means "any type". When the centre has its own type list, the
    /// slot may only narrow it, never extend it.
    /// </summary>
    private async Task<AllowedTypesResult> ResolveAllowedExaminationTypesAsync(
        int hospitalId, IReadOnlyList<int>? ids)
    {
        if (ids == null || ids.Count == 0)
        {
            return new AllowedTypesResult(Array.Empty<ExaminationType>(), null);
        }

        var distinctIds = ids.Where(id => id > 0).Distinct().ToList();
        if (distinctIds.Count == 0)
        {
            return new AllowedTypesResult(Array.Empty<ExaminationType>(), null);
        }

        var types = await _context.ExaminationTypes
            .Include(type => type.NameTranslation)
            .Where(type => distinctIds.Contains(type.Id) && type.IsActive)
            .ToListAsync();

        if (types.Count != distinctIds.Count)
        {
            return new AllowedTypesResult(
                Array.Empty<ExaminationType>(),
                "Některý z vybraných typů vyšetření neexistuje.");
        }

        var configuredIds = await _context.HospitalExaminationTypes
            .Where(link => link.HospitalId == hospitalId && link.ExaminationType.IsActive)
            .Select(link => link.ExaminationTypeId)
            .ToListAsync();

        if (configuredIds.Count > 0 && distinctIds.Any(id => !configuredIds.Contains(id)))
        {
            return new AllowedTypesResult(
                Array.Empty<ExaminationType>(),
                "Vybraný typ vyšetření není pro toto centrum povolený.");
        }

        return new AllowedTypesResult(types, null);
    }
}

public class CreateReservationSlotsRequest
{
    public int HospitalId { get; set; }
    public List<CreateReservationSlotItemRequest> Slots { get; set; } = new();

    /// <summary>Allowed examination types applied to every slot unless a slot overrides them.</summary>
    public List<int>? AllowedExaminationTypeIds { get; set; }

    public string? Language { get; set; } = "en";
}

public class CreateReservationSlotItemRequest
{
    public DateTime StartDateTime { get; set; }
    public DateTime EndDateTime { get; set; }
    public string? PublicNote { get; set; }
    public string? InternalNote { get; set; }
    public string? Status { get; set; }

    /// <summary>Per-slot override; empty list means "any type".</summary>
    public List<int>? AllowedExaminationTypeIds { get; set; }
}

public class UpdateReservationSlotRequest
{
    public DateTime? StartDateTime { get; set; }
    public DateTime? EndDateTime { get; set; }
    public string? PublicNote { get; set; }
    public string? InternalNote { get; set; }
    public string? Status { get; set; }

    /// <summary>Null keeps the current set; an empty list clears it to "any type".</summary>
    public List<int>? AllowedExaminationTypeIds { get; set; }

    public string? Language { get; set; } = "en";
}

public class BlockReservationSlotRequest
{
    public int? PersonId { get; set; }
    public BlockReservationSlotPersonRequest? NewPerson { get; set; }
    public int ExaminationTypeId { get; set; }
    public string? Language { get; set; } = "en";
}

public class BlockReservationSlotPersonRequest
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
}

public class ConfirmReservationSlotRequest
{
    public int DoctorId { get; set; }
}

public class CopyReservationSlotsDayRequest
{
    public DateTime SourceDate { get; set; }
    public DateTime TargetDate { get; set; }
    public bool PreserveStatus { get; set; }
    public string? Language { get; set; } = "en";
}

public class ExaminationTypeOptionDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ReservationSlotDto
{
    public int Id { get; set; }
    public int HospitalId { get; set; }
    public string? HospitalName { get; set; }
    public int? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public int? PersonId { get; set; }
    public string? PersonName { get; set; }

    /// <summary>Contact from a public request that has not been confirmed yet.</summary>
    public string? PendingPersonName { get; set; }
    public string? PendingPersonEmail { get; set; }
    public string? PendingPersonPhoneNumber { get; set; }
    public bool HasPendingPerson { get; set; }

    public int? ExaminationTypeId { get; set; }
    public string? ExaminationTypeName { get; set; }

    /// <summary>Types that may be booked into this slot; empty means any type.</summary>
    public List<ExaminationTypeOptionDto> AllowedExaminationTypes { get; set; } = new();
    public bool AllowsAnyExaminationType { get; set; }

    public DateTime StartDateTime { get; set; }
    public DateTime EndDateTime { get; set; }
    public string? PublicNote { get; set; }
    public string? InternalNote { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public static class ReservationSlotQueryExtensions
{
    /// <summary>
    /// The standard Include set for reservation slots: hospital, doctor (with
    /// person), person and examination type (with translation).
    /// </summary>
    public static IQueryable<ReservationSlot> IncludeSlotDetails(this IQueryable<ReservationSlot> query)
    {
        return query
            .Include(slot => slot.Hospital)
            .Include(slot => slot.Doctor)
            .ThenInclude(doctor => doctor!.Person)
            .Include(slot => slot.Person)
            .Include(slot => slot.ExaminationType)
            .ThenInclude(type => type!.NameTranslation)
            .Include(slot => slot.AllowedExaminationTypes)
            .ThenInclude(type => type.NameTranslation);
    }
}
