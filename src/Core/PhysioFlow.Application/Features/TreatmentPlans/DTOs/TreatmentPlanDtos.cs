using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Appointments;

namespace PhysioFlow.Application.Features.TreatmentPlans;

public sealed record TreatmentPlanListItemDto(
    int Id,
    int ClientId,
    string ClientName,
    int TherapistId,
    string TherapistName,
    string TherapistColorTag,
    string Title,
    string Status,
    int CompletedSessions,
    int TotalSessions,
    int ProgressPercentage,
    string Frequency,
    string Modalities,
    DateTime StartDate);

public sealed record TreatmentPlanAppointmentDto(
    int Id,
    DateTime AppointmentDate,
    string StartTime,
    string EndTime,
    int? SessionNumber,
    string Status,
    int? PainLevelAfter,
    string? ClinicalNotes);

public sealed record TreatmentPlanDetailDto(
    int Id,
    int ClientId,
    string ClientName,
    string? ClientPhone,
    int TherapistId,
    string TherapistName,
    string TherapistTitle,
    string TherapistColorTag,
    string Title,
    string Status,
    int CompletedSessions,
    int TotalSessions,
    int ProgressPercentage,
    string Frequency,
    string Modalities,
    string? MedicationAndHomeCare,
    string? HomeExercises,
    string? ConsultationDiagnosis,
    DateTime StartDate,
    DateTime? ExpectedEndDate,
    string ConcurrencyStamp,
    IReadOnlyList<TreatmentPlanAppointmentDto> Appointments);

public sealed class CreateTreatmentPlanRequest
{
    [Required]
    public int ClientId { get; set; }
    [Required]
    public int TherapistId { get; set; }
    public int? ConsultationId { get; set; }
    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;
    [Range(1, 100)]
    public int TotalSessions { get; set; } = 10;
    [StringLength(120)]
    public string Frequency { get; set; } = string.Empty;
    [StringLength(600)]
    public string Modalities { get; set; } = string.Empty;
    [StringLength(1000)]
    public string? MedicationAndHomeCare { get; set; }
    [StringLength(1000)]
    public string? HomeExercises { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? ExpectedEndDate { get; set; }

    public IReadOnlyList<ClientOptionDto> Clients { get; set; } = [];
    public IReadOnlyList<TherapistOptionDto> Therapists { get; set; } = [];
}

public interface ITreatmentPlanService
{
    Task<PagedResult<TreatmentPlanListItemDto>> GetPlansAsync(string? status, int page = 1, int pageSize = 24, CancellationToken cancellationToken = default);
    Task<CreateTreatmentPlanRequest> GetCreatePageAsync(int? clientId, int? consultationId, CancellationToken cancellationToken = default);
    Task<Result<int>> CreatePlanAsync(CreateTreatmentPlanRequest request, CancellationToken cancellationToken = default);
    Task<TreatmentPlanDetailDto?> GetPlanDetailsAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<int>> IncrementSessionAsync(int id, string? concurrencyStamp, CancellationToken cancellationToken = default);
}
