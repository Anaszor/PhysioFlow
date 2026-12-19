using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;

namespace PhysioFlow.Application.Features.Clients;

public sealed record ClientListItemDto(
    int Id,
    string FullName,
    string Phone,
    int Age,
    string Gender,
    string? Occupation,
    string? LatestBodyPart,
    string? LatestInjuryType,
    int ActivePlansCount,
    int AppointmentsCount);

public sealed record ClientIntakeSummaryDto(
    int Id,
    string BodyPart,
    string InjuryType,
    string? InjuryCause,
    int PainLevel,
    string? PainDescription,
    string? Symptoms,
    string? MedicalHistoryFlags,
    bool HasRadiologyReports,
    DateTime OnsetDate,
    DateTimeOffset CreatedAtUtc);

public sealed record ClientConsultationSummaryDto(
    int Id,
    DateTime ConsultationDate,
    string TherapistName,
    string ChiefComplaint,
    string Diagnosis,
    string? RangeOfMotionFindings,
    string? MuscleStrengthTests,
    string? TreatmentGoals,
    string? ClinicalNotes);

public sealed record ClientPlanSummaryDto(
    int Id,
    string Title,
    string TherapistName,
    string Status,
    int CompletedSessions,
    int TotalSessions,
    int ProgressPercentage,
    string Frequency,
    string Modalities,
    DateTime StartDate);

public sealed record ClientAppointmentSummaryDto(
    int Id,
    DateTime AppointmentDate,
    string StartTime,
    string EndTime,
    string TherapistName,
    string TherapistColorTag,
    string Status,
    int? SessionNumber,
    int? PainLevelAfter,
    string? ClinicalNotes);

public sealed record ClientDetailDto(
    int Id,
    string FullName,
    string Phone,
    string? Email,
    string Gender,
    DateTime DateOfBirth,
    int Age,
    string? Occupation,
    string? NationalId,
    string? EmergencyContact,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string ConcurrencyStamp,
    IReadOnlyList<ClientIntakeSummaryDto> IntakeForms,
    IReadOnlyList<ClientConsultationSummaryDto> Consultations,
    IReadOnlyList<ClientPlanSummaryDto> TreatmentPlans,
    IReadOnlyList<ClientAppointmentSummaryDto> Appointments);

public sealed class CreateClientRequest
{
    [Required]
    [StringLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [Phone]
    [StringLength(32)]
    public string Phone { get; set; } = string.Empty;

    [EmailAddress]
    [StringLength(256)]
    public string? Email { get; set; }

    public string Gender { get; set; } = "Male";
    public DateTime DateOfBirth { get; set; }
    [StringLength(120)]
    public string? Occupation { get; set; }
    [StringLength(64)]
    public string? NationalId { get; set; }
    [StringLength(120)]
    public string? EmergencyContact { get; set; }
    [StringLength(1000)]
    public string? Notes { get; set; }
}

public sealed class UpdateClientRequest
{
    public int Id { get; set; }
    [Required]
    [StringLength(100)]
    public string FullName { get; set; } = string.Empty;
    [Required]
    [Phone]
    [StringLength(32)]
    public string Phone { get; set; } = string.Empty;
    [EmailAddress]
    [StringLength(256)]
    public string? Email { get; set; }
    public string Gender { get; set; } = "Male";
    public DateTime DateOfBirth { get; set; }
    [StringLength(120)]
    public string? Occupation { get; set; }
    [StringLength(64)]
    public string? NationalId { get; set; }
    [StringLength(120)]
    public string? EmergencyContact { get; set; }
    [StringLength(1000)]
    public string? Notes { get; set; }
    public string ConcurrencyStamp { get; set; } = string.Empty;
}

public sealed record QuickUpdateClientRequest(
    int Id,
    string FullName,
    string Phone,
    string? Occupation,
    string? NationalId,
    string? Notes);

public interface IClientService
{
    Task<PagedResult<ClientListItemDto>> GetClientsAsync(string? search, int page = 1, int pageSize = 25, CancellationToken cancellationToken = default);
    Task<ClientDetailDto?> GetClientDetailsAsync(int id, CancellationToken cancellationToken = default);
    Task<UpdateClientRequest?> GetClientForEditAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<int>> CreateClientAsync(CreateClientRequest request, CancellationToken cancellationToken = default);
    Task<Result> UpdateClientAsync(UpdateClientRequest request, CancellationToken cancellationToken = default);
    Task<Result> QuickUpdateClientAsync(QuickUpdateClientRequest request, CancellationToken cancellationToken = default);
    Task<Result<string>> SoftDeleteClientAsync(int id, CancellationToken cancellationToken = default);
}
