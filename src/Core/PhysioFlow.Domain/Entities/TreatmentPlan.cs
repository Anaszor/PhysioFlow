using PhysioFlow.Domain.Common;

namespace PhysioFlow.Domain.Entities;

public class TreatmentPlan : AuditableEntity
{
    public int ClientId { get; set; }
    public virtual Client? Client { get; set; }

    public int TherapistId { get; set; }
    public virtual Therapist? Therapist { get; set; }

    public int? ConsultationId { get; set; }
    public virtual Consultation? Consultation { get; set; }

    public string Title { get; set; } = string.Empty;
    public int TotalSessions { get; set; } = 10;
    public int CompletedSessions { get; set; }
    public string Frequency { get; set; } = string.Empty;
    public string Modalities { get; set; } = string.Empty;
    public string? MedicationAndHomeCare { get; set; }
    public string? HomeExercises { get; set; }
    public string Status { get; set; } = "Active";
    public DateTime StartDate { get; set; }
    public DateTime? ExpectedEndDate { get; set; }

    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    public int ProgressPercentage => TotalSessions > 0
        ? (int)Math.Round((double)CompletedSessions / TotalSessions * 100)
        : 0;
}
