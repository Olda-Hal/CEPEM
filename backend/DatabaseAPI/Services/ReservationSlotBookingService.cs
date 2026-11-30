using DatabaseAPI.Controllers;
using DatabaseAPI.Data;
using DatabaseAPI.DatabaseModels;
using DatabaseAPI.Utils;
using Microsoft.EntityFrameworkCore;

namespace DatabaseAPI.Services;

public enum BookingOutcomeKind
{
    Success,
    SlotNotFound,
    NotAvailable,
    TypeNotFound,
    TypeNotAllowed,
    PersonRequired,
    PersonNotFound,
    InvalidPerson,
    Conflict
}

public sealed record BookingPersonInput(
    string FirstName,
    string LastName,
    string? Email,
    string? PhoneNumber);

public sealed record BookingRequest(
    int SlotId,
    int ExaminationTypeId,
    int? PersonId,
    BookingPersonInput? NewPerson,
    int? HospitalId = null);

public sealed record BookingOutcome(
    BookingOutcomeKind Kind,
    ReservationSlot? Slot = null,
    string? Error = null);

public interface IReservationSlotBookingService
{
    /// <summary>
    /// Books an available slot (status becomes Blocked). The admin and public
    /// booking paths share this implementation so validation and the
    /// double-booking guard are identical.
    /// </summary>
    Task<BookingOutcome> BookAsync(
        BookingRequest request,
        bool allowExistingPerson,
        bool requireFuture,
        string? countryCode,
        CancellationToken cancellationToken = default);
}

public class ReservationSlotBookingService : IReservationSlotBookingService
{
    private readonly DatabaseContext _context;
    private readonly IPersonMatchingService _personMatchingService;

    public ReservationSlotBookingService(
        DatabaseContext context,
        IPersonMatchingService personMatchingService)
    {
        _context = context;
        _personMatchingService = personMatchingService;
    }

    public async Task<BookingOutcome> BookAsync(
        BookingRequest request,
        bool allowExistingPerson,
        bool requireFuture,
        string? countryCode,
        CancellationToken cancellationToken = default)
    {
        // SERIALIZABLE closes the check-then-write race: two callers can both
        // read an available slot, but only one UPDATE survives.
        await using var transaction = await _context.Database
            .BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);

        var slot = await _context.ReservationSlots
            .IncludeSlotDetails()
            .AsSplitQuery()
            .FirstOrDefaultAsync(candidate => candidate.Id == request.SlotId, cancellationToken);

        if (slot == null || (request.HospitalId.HasValue && slot.HospitalId != request.HospitalId.Value))
        {
            return new BookingOutcome(BookingOutcomeKind.SlotNotFound);
        }

        if (slot.Status != SlotStatus.Available)
        {
            return new BookingOutcome(BookingOutcomeKind.NotAvailable, Error: "Slot is no longer available");
        }

        if (requireFuture && SlotTime.AsUtc(slot.StartDateTime) <= DateTime.UtcNow)
        {
            return new BookingOutcome(BookingOutcomeKind.NotAvailable, Error: "Slot is in the past");
        }

        var typeExists = await _context.ExaminationTypes
            .AnyAsync(type => type.Id == request.ExaminationTypeId, cancellationToken);
        if (!typeExists)
        {
            return new BookingOutcome(BookingOutcomeKind.TypeNotFound);
        }

        var allowedIds = slot.AllowedExaminationTypes.Select(type => type.Id).ToHashSet();
        if (allowedIds.Count > 0 && !allowedIds.Contains(request.ExaminationTypeId))
        {
            return new BookingOutcome(BookingOutcomeKind.TypeNotAllowed);
        }

        if (allowedIds.Count == 0)
        {
            var hospitalIds = await _context.HospitalExaminationTypes
                .Where(link => link.HospitalId == slot.HospitalId)
                .Select(link => link.ExaminationTypeId)
                .ToListAsync(cancellationToken);

            if (hospitalIds.Count > 0 && !hospitalIds.Contains(request.ExaminationTypeId))
            {
                return new BookingOutcome(BookingOutcomeKind.TypeNotAllowed);
            }
        }

        var personId = request.PersonId;
        if (personId.HasValue)
        {
            if (!allowExistingPerson)
            {
                return new BookingOutcome(BookingOutcomeKind.PersonRequired);
            }

            var personExists = await _context.Persons
                .AnyAsync(person => person.Id == personId.Value, cancellationToken);
            if (!personExists)
            {
                return new BookingOutcome(BookingOutcomeKind.PersonNotFound);
            }
        }
        else if (request.NewPerson != null)
        {
            if (string.IsNullOrWhiteSpace(request.NewPerson.FirstName) ||
                string.IsNullOrWhiteSpace(request.NewPerson.LastName))
            {
                return new BookingOutcome(BookingOutcomeKind.InvalidPerson);
            }

            var matchedPerson = await _personMatchingService.FindUniquePersonByContactsAsync(
                request.NewPerson.Email, request.NewPerson.PhoneNumber, cancellationToken);

            personId = matchedPerson?.Id ??
                (await CreatePersonAsync(request.NewPerson, countryCode, cancellationToken)).Id;
        }
        else
        {
            return new BookingOutcome(BookingOutcomeKind.PersonRequired);
        }

        slot.PersonId = personId!.Value;
        slot.ExaminationTypeId = request.ExaminationTypeId;
        slot.Status = SlotStatus.Blocked;
        slot.IntakeReminderSentAtUtc = null;
        slot.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (MySqlConnector.MySqlException ex) when (
            ex.ErrorCode == MySqlConnector.MySqlErrorCode.LockDeadlock ||
            ex.ErrorCode == MySqlConnector.MySqlErrorCode.LockWaitTimeout)
        {
            return new BookingOutcome(BookingOutcomeKind.Conflict, Error: "Slot was booked concurrently");
        }

        var saved = await _context.ReservationSlots
            .AsNoTracking()
            .Where(candidate => candidate.Id == slot.Id)
            .IncludeSlotDetails()
            .AsSplitQuery()
            .FirstAsync(cancellationToken);

        return new BookingOutcome(BookingOutcomeKind.Success, saved);
    }

    private async Task<Person> CreatePersonAsync(
        BookingPersonInput input,
        string? countryCode,
        CancellationToken cancellationToken)
    {
        var uid = $"res-{Guid.NewGuid():N}";
        while (await _context.Persons.AnyAsync(person => person.UID == uid, cancellationToken))
        {
            uid = $"res-{Guid.NewGuid():N}";
        }

        var person = new Person
        {
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            Gender = "Unknown",
            CountryCode = CountryScopeMapper.NormalizeCode(countryCode),
            UID = uid,
            Active = true
        };

        _context.Persons.Add(person);
        await _context.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(input.PhoneNumber) || !string.IsNullOrWhiteSpace(input.Email))
        {
            var contact = new Contact();
            _context.Contacts.Add(contact);
            await _context.SaveChangesAsync(cancellationToken);

            _context.ContactToObjects.Add(new ContactToObject
            {
                ContactId = contact.Id,
                ObjectId = person.Id,
                ObjectType = ContactObjectType.Person,
                PersonId = person.Id
            });

            if (!string.IsNullOrWhiteSpace(input.PhoneNumber))
            {
                _context.ContactPhoneNumbers.Add(new ContactPhoneNumber
                {
                    ContactId = contact.Id,
                    PhoneNumber = input.PhoneNumber.Trim()
                });
            }

            if (!string.IsNullOrWhiteSpace(input.Email))
            {
                _context.ContactEmails.Add(new ContactEmail
                {
                    ContactId = contact.Id,
                    Email = input.Email.Trim()
                });
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        return person;
    }
}
