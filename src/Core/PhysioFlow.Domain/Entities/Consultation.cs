using PhysioFlow.Domain.Common;

namespace PhysioFlow.Domain.Entities;

public class Consultation : AuditableEntity
{
    public int ClientId { get; set; }
    public virtual Client? Client { get; set; }

    public int TherapistId { get; set; }
    public virtual Therapist? Therapist { get; set; }

    public DateTime ConsultationDate { get; set; }
    public string ChiefComplaint { get; set; } = string.Empty;
    public string? RangeOfMotionFindings { get; set; }
    public string? MuscleStrengthTests { get; set; }
    public string Diagnosis { get; set; } = string.Empty;
    public string? TreatmentGoals { get; set; }
    public string? ClinicalNotes { get; set; }

    public virtual ICollection<TreatmentPlan> TreatmentPlans { get; set; } = new List<TreatmentPlan>();
}
