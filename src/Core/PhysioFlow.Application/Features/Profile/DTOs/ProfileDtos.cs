using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Common.Models;

namespace PhysioFlow.Application.Features.Profile;

public sealed record ProfileDto(
    string UserId,
    string FullName,
    string Email,
    string? PendingEmail,
    string? PhoneNumber,
    string? RoleTitle,
    string Role,
    IReadOnlyList<string> Permissions,
    string PreferredLanguage,
    string TimeZoneId,
    bool EmailNotificationsEnabled,
    Guid? AvatarFileId,
    bool TwoFactorEnabled,
    int RecoveryCodesLeft,
    string ConcurrencyStamp,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Explicit self-service update DTO. Privileged fields (Roles, Permissions, IsActive, TherapistId, LockoutEnd)
/// are intentionally excluded to eliminate over-posting / mass-assignment vulnerabilities.
/// </summary>
public sealed class UpdateProfileRequest
{
    [Required]
    [StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [StringLength(120)]
    public string? RoleTitle { get; set; }

    [Phone]
    [StringLength(32)]
    public string? PhoneNumber { get; set; }

    [Required]
    public string PreferredLanguage { get; set; } = "ar";

    [Required]
    [StringLength(64)]
    public string TimeZoneId { get; set; } = "Asia/Amman";

    public bool EmailNotificationsEnabled { get; set; } = true;

    [Required]
    public string ConcurrencyStamp { get; set; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
    [Required]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 8)]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(NewPassword))]
    [DataType(DataType.Password)]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}

public sealed class RequestEmailChangeRequest
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string NewEmail { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;
}

public sealed class ConfirmEmailChangeRequest
{
    [Required]
    [StringLength(12, MinimumLength = 6)]
    public string VerificationCode { get; set; } = string.Empty;
}

public sealed record MfaSetupDto(
    bool IsEnabled,
    string SharedKey,
    string AuthenticatorUri,
    int RecoveryCodesLeft);

public sealed class VerifyMfaRequest
{
    [Required]
    [StringLength(10, MinimumLength = 6)]
    public string Code { get; set; } = string.Empty;
}

public interface IProfileService
{
    Task<ProfileDto> GetMyProfileAsync(CancellationToken cancellationToken = default);
    Task<Result<ProfileDto>> UpdateMyProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default);
    Task<Result> UpdatePreferredLanguageAsync(string language, CancellationToken cancellationToken = default);
    Task<Result> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default);
    Task<Result<string>> RequestEmailChangeAsync(RequestEmailChangeRequest request, CancellationToken cancellationToken = default);
    Task<Result> ConfirmEmailChangeAsync(ConfirmEmailChangeRequest request, CancellationToken cancellationToken = default);
    Task<Result<Guid>> UploadAvatarAsync(FileUploadDescriptor file, CancellationToken cancellationToken = default);
    Task<Result> RemoveAvatarAsync(CancellationToken cancellationToken = default);
    Task<MfaSetupDto> GetMfaSetupAsync(CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<string>>> EnableMfaAsync(VerifyMfaRequest request, CancellationToken cancellationToken = default);
    Task<Result> DisableMfaAsync(string currentPassword, CancellationToken cancellationToken = default);
    Task<Result> RevokeOtherSessionsAsync(CancellationToken cancellationToken = default);
}
