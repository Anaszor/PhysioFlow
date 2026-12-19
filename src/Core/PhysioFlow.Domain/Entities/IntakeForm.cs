using PhysioFlow.Domain.Common;

namespace PhysioFlow.Domain.Entities;

public class IntakeForm : AuditableEntity
{
    public int ClientId { get; set; }
    public virtual Client? Client { get; set; }

    public string BodyPart { get; set; } = string.Empty;
    public string InjuryType { get; set; } = string.Empty;
    public string? InjuryCause { get; set; }
    public DateTime OnsetDate { get; set; }
    public int PainLevel { get; set; } = 5;
    public string? PainDescription { get; set; }
    public string? Symptoms { get; set; }
    public string? AggravatingFactors { get; set; }
    public string? RelievingFactors { get; set; }
    public string? MedicalHistoryFlags { get; set; }
    public bool HasRadiologyReports { get; set; }
}
