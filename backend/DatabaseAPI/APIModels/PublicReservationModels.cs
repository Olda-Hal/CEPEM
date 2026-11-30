namespace DatabaseAPI.APIModels;

/// <summary>
/// Public (website) projections deliberately exclude patient names, internal
/// notes, doctor identities and other staff-only fields.
/// </summary>
public class PublicHospitalDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? CompanyIco { get; set; }
    public string? CompanyName { get; set; }
    public PublicHospitalAddressDto? Address { get; set; }
    public int CountryScopeId { get; set; }
}

public class PublicHospitalAddressDto
{
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; }
}

public class PublicExaminationTypeDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class PublicReservationSlotDto
{
    public int Id { get; set; }
    public int HospitalId { get; set; }
    public string Status { get; set; } = "AVAILABLE";
    public DateTime StartDateTime { get; set; }
    public DateTime EndDateTime { get; set; }
    public string? PublicNote { get; set; }

    /// <summary>True when the slot accepts any examination type allowed by the centre.</summary>
    public bool AllowsAnyExaminationType { get; set; }

    public List<PublicExaminationTypeDto> AllowedExaminationTypes { get; set; } = new();
}

public class PublicBookingRequest
{
    public int ExaminationTypeId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? PhoneNumber { get; set; }
}

public class PublicBookingResultDto
{
    public int SlotId { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime StartDateTime { get; set; }
    public DateTime EndDateTime { get; set; }
    public int ExaminationTypeId { get; set; }
    public string? ExaminationTypeName { get; set; }
}
