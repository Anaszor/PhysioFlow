using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Appointments;

namespace PhysioFlow.Application.Features.Users;

public sealed record StaffUserDto(
    string Id,
    string FullName,
    string Email,
    string Role,
    string? RoleTitle,
    int? TherapistId,
    string? LinkedTherapist,
    bool IsActive,
    bool TwoFactorEnabled,
    DateTimeOffset CreatedAtUtc);

public sealed class CreateStaffRequest
{
    [Required]
    [StringLength(120)]
    public string FullName { get; set; } = string.Empty;
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
    [Required]
    [StringLength(100, MinimumLength = 8)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;
    [Required]
    public string Role { get; set; } = string.Empty;
    [StringLength(120)]
    public string? RoleTitle { get; set; }
    public int? TherapistId { get; set; }

    public IReadOnlyList<TherapistOptionDto> Therapists { get; set; } = [];
}

public sealed class EditStaffRequest
{
    public string Id { get; set; } = string.Empty;
    [Required]
    [StringLength(120)]
    public string FullName { get; set; } = string.Empty;
    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
    [StringLength(100, MinimumLength = 8)]
    [DataType(DataType.Password)]
    public string? NewPassword { get; set; }
    [Required]
    public string Role { get; set; } = string.Empty;
    [StringLength(120)]
    public string? RoleTitle { get; set; }
    public int? TherapistId { get; set; }
    public bool IsActive { get; set; } = true;
    public string ConcurrencyStamp { get; set; } = string.Empty;

    public IReadOnlyList<TherapistOptionDto> Therapists { get; set; } = [];
}

public interface IUserManagementService
{
    Task<PagedResult<StaffUserDto>> GetStaffUsersAsync(int page = 1, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<CreateStaffRequest> GetCreateStaffPageAsync(CancellationToken cancellationToken = default);
    Task<Result<string>> CreateStaffAsync(CreateStaffRequest request, CancellationToken cancellationToken = default);
    Task<EditStaffRequest?> GetEditStaffPageAsync(string id, CancellationToken cancellationToken = default);
    Task<Result> UpdateStaffAsync(EditStaffRequest request, CancellationToken cancellationToken = default);
    Task<Result> SoftDeleteStaffAsync(string id, CancellationToken cancellationToken = default);
}
