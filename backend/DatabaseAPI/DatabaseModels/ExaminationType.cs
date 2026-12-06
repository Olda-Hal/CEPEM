namespace DatabaseAPI.DatabaseModels;

public class ExaminationType
{
    public int Id { get; set; }

    public int? NameTranslationId { get; set; }
    public Translation? NameTranslation { get; set; }

    /// <summary>
    /// Deactivated types disappear from the centre configuration and booking
    /// menus. Existing examinations/reservations keep the reference for
    /// historical records.
    /// </summary>
    public bool IsActive { get; set; } = true;

    // Navigation properties
    public ICollection<Examination> Examinations { get; set; } = new List<Examination>();
    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
    public ICollection<HospitalExaminationType> HospitalExaminationTypes { get; set; } = new List<HospitalExaminationType>();
}
