using PhysioFlow.Domain.Common;

namespace PhysioFlow.Domain.Entities;

public class Therapist : AuditableEntity
{
    public string FullName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Specialization { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string ColorTag { get; set; } = "#0f766e";
    public bool IsActive { get; set; } = true;

    public virtual ICollection<Consultation> Consultations { get; set; } = new List<Consultation>();
    public virtual ICollection<TreatmentPlan> TreatmentPlans { get; set; } = new List<TreatmentPlan>();
    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}
