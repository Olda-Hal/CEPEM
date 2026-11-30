using System.ComponentModel.DataAnnotations.Schema;

namespace DatabaseAPI.DatabaseModels;

/// <summary>
/// Join row: which examination types may be booked into a reservation slot.
/// A slot with no rows accepts any valid examination type (legacy behaviour).
/// </summary>
[Table("ReservationSlotExaminationTypes")]
public class ReservationSlotExaminationType
{
    public int ReservationSlotId { get; set; }

    [ForeignKey(nameof(ReservationSlotId))]
    public ReservationSlot ReservationSlot { get; set; } = null!;

    public int ExaminationTypeId { get; set; }

    [ForeignKey(nameof(ExaminationTypeId))]
    public ExaminationType ExaminationType { get; set; } = null!;
}
