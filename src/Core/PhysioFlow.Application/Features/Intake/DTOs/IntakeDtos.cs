using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Appointments;

namespace PhysioFlow.Application.Features.Intake;

public sealed class CreateIntakeRequest
{
    public bool IsNewClient { get; set; } = true;
    public int? ExistingClientId { get; set; }

    // New client fields
    [StringLength(100)]
    public string FullName { get; set; } = string.Empty;
    [Phone]
    [StringLength(32)]
    public string Phone { get; set; } = string.Empty;
    public string Gender { get; set; } = "Male";
    public DateTime DateOfBirth { get; set; }
    [StringLength(120)]
    public string? Occupation { get; set; }

    // Intake fields
    [Required]
    [StringLength(160)]
    public string BodyPart { get; set; } = string.Empty;
    [Required]
    [StringLength(160)]
    public string InjuryType { get; set; } = string.Empty;
    [StringLength(240)]
    public string? InjuryCause { get; set; }
    public DateTime OnsetDate { get; set; }
    [Range(1, 10)]
    public int PainLevel { get; set; } = 5;
    [StringLength(240)]
    public string? PainDescription { get; set; }
    [StringLength(400)]
    public string? Symptoms { get; set; }
    [StringLength(300)]
    public string? MedicalHistoryFlags { get; set; }
    public bool HasRadiologyReports { get; set; }

    public IReadOnlyList<ClientOptionDto> ClientsList { get; set; } = [];
}

public interface IIntakeService
{
    Task<CreateIntakeRequest> GetNewIntakePageAsync(int? clientId, CancellationToken cancellationToken = default);
    Task<Result<int>> CreateIntakeAsync(CreateIntakeRequest request, CancellationToken cancellationToken = default);
}
