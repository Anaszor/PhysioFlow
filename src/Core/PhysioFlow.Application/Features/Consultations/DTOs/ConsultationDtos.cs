using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Appointments;

namespace PhysioFlow.Application.Features.Consultations;

public sealed class CreateConsultationRequest
{
    [Required]
    public int ClientId { get; set; }
    [Required]
    public int TherapistId { get; set; }
    public DateTime ConsultationDate { get; set; }
    [Required]
    [StringLength(1000)]
    public string ChiefComplaint { get; set; } = string.Empty;
    [StringLength(1000)]
    public string? RangeOfMotionFindings { get; set; }
    [StringLength(1000)]
    public string? MuscleStrengthTests { get; set; }
    [Required]
    [StringLength(500)]
    public string Diagnosis { get; set; } = string.Empty;
    [StringLength(1000)]
    public string? TreatmentGoals { get; set; }
    [StringLength(1000)]
    public string? ClinicalNotes { get; set; }

    public string? ClientName { get; set; }
    public string? ClientPhone { get; set; }
    public int? ClientAge { get; set; }
    public string? ClientOccupation { get; set; }
    public IReadOnlyList<ClientOptionDto> Clients { get; set; } = [];
    public IReadOnlyList<TherapistOptionDto> Therapists { get; set; } = [];
}

public interface IConsultationService
{
    Task<CreateConsultationRequest> GetCreatePageAsync(int? clientId, CancellationToken cancellationToken = default);
    Task<Result<int>> CreateConsultationAsync(CreateConsultationRequest request, CancellationToken cancellationToken = default);
}
