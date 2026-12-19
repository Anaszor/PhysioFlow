using PhysioFlow.Domain.Common;

namespace PhysioFlow.Domain.Entities;

public class Client : AuditableEntity
{
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string Gender { get; set; } = "Male";
    public DateTime DateOfBirth { get; set; }
    public string? Occupation { get; set; }
    public string? NationalId { get; set; }
    public string? EmergencyContact { get; set; }
    public string? Notes { get; set; }

    public virtual ICollection<IntakeForm> IntakeForms { get; set; } = new List<IntakeForm>();
    public virtual ICollection<Consultation> Consultations { get; set; } = new List<Consultation>();
    public virtual ICollection<TreatmentPlan> TreatmentPlans { get; set; } = new List<TreatmentPlan>();
    public virtual ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    public int CalculateAge(DateOnly referenceDate)
    {
        var dob = DateOnly.FromDateTime(DateOfBirth);
        var age = referenceDate.Year - dob.Year;
        if (referenceDate < dob.AddYears(age))
        {
            age--;
        }
        return Math.Max(0, age);
    }
}
