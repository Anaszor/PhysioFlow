using PhysioFlow.Domain.Common;
using PhysioFlow.Domain.Enums;

namespace PhysioFlow.Domain.Entities;

public class Appointment : AuditableEntity
{
    public int ClientId { get; set; }
    public virtual Client? Client { get; set; }

    public int TherapistId { get; set; }
    public virtual Therapist? Therapist { get; set; }

    public int? TreatmentPlanId { get; set; }
    public virtual TreatmentPlan? TreatmentPlan { get; set; }

    public DateTime AppointmentDate { get; set; }
    public string StartTime { get; set; } = "10:00";
    public string EndTime { get; set; } = "11:00";
    public int? SessionNumber { get; set; }
    public string Status { get; set; } = AppointmentStatus.Scheduled;

    public string? SessionNotes { get; set; }
    public int? PainLevelAfter { get; set; }
    public string? TechniquesUsed { get; set; }
    public string? PatientResponse { get; set; }
    public string? ClinicalNotes { get; set; }
    public string? NextSessionPlan { get; set; }

    /// <summary>
    /// Legacy inline signature column kept strictly for backward compatibility with pre-migration records.
    /// New signatures are persisted in Object Storage and referenced via <see cref="PatientSignatureFileId"/>.
    /// </summary>
    public string? PatientSignature { get; set; }

    public Guid? PatientSignatureFileId { get; set; }
    public virtual StoredFile? PatientSignatureFile { get; set; }

    public string? CompletedByDoctorName { get; set; }
}
