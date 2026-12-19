using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;

namespace PhysioFlow.Application.Features.Therapists;

public sealed record TherapistListItemDto(
    int Id,
    string FullName,
    string Title,
    string Specialization,
    string Phone,
    string Email,
    string ColorTag,
    bool IsActive,
    int AppointmentsCount,
    int ConsultationsCount,
    int TreatmentPlansCount);

public sealed class UpsertTherapistRequest
{
    public int Id { get; set; }
    [Required]
    [StringLength(120)]
    public string FullName { get; set; } = string.Empty;
    [StringLength(160)]
    public string Title { get; set; } = string.Empty;
    [StringLength(200)]
    public string Specialization { get; set; } = string.Empty;
    [Phone]
    [StringLength(32)]
    public string Phone { get; set; } = string.Empty;
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;
    [StringLength(16)]
    public string ColorTag { get; set; } = "#0f766e";
    public bool IsActive { get; set; } = true;
    public string ConcurrencyStamp { get; set; } = string.Empty;
}

public interface ITherapistService
{
    Task<IReadOnlyList<TherapistListItemDto>> GetTherapistsAsync(CancellationToken cancellationToken = default);
    Task<UpsertTherapistRequest?> GetTherapistForEditAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<int>> CreateTherapistAsync(UpsertTherapistRequest request, CancellationToken cancellationToken = default);
    Task<Result> UpdateTherapistAsync(UpsertTherapistRequest request, CancellationToken cancellationToken = default);
    Task<Result<bool>> ToggleStatusAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<(bool WasSoftDeleted, string FullName)>> RemoveOrDeactivateAsync(int id, CancellationToken cancellationToken = default);
}
