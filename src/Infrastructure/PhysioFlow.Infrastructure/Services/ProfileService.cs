using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Identity;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Profile;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Domain.Exceptions;
using PhysioFlow.Infrastructure.Identity;

namespace PhysioFlow.Infrastructure.Services;

public sealed class ProfileService : IProfileService
{
    private const long MaxAvatarBytes = 2 * 1024 * 1024; // 2 MB
    private static readonly HashSet<string> SupportedLanguages = new(StringComparer.OrdinalIgnoreCase) { "ar", "en" };

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTime;
    private readonly IFileStorage _fileStorage;
    private readonly IAuditLogger _auditLogger;

    public ProfileService(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ICurrentUser currentUser,
        IDateTimeProvider dateTime,
        IFileStorage fileStorage,
        IAuditLogger auditLogger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _currentUser = currentUser;
        _dateTime = dateTime;
        _fileStorage = fileStorage;
        _auditLogger = auditLogger;
    }

    public async Task<ProfileDto> GetMyProfileAsync(CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        return await MapProfileAsync(user);
    }

    public async Task<Result<ProfileDto>> UpdateMyProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();

        if (!string.Equals(user.ConcurrencyStamp, request.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        var normalizedLang = SupportedLanguages.Contains(request.PreferredLanguage)
            ? request.PreferredLanguage.ToLowerInvariant()
            : "ar";

        var oldValues = new
        {
            user.FullName,
            user.RoleTitle,
            user.PhoneNumber,
            user.PreferredLanguage,
            user.TimeZoneId,
            user.EmailNotificationsEnabled
        };

        // Explicit field-by-field mapping — privileged fields (Roles, IsActive, TherapistId) are never touched.
        user.FullName = request.FullName.Trim();
        user.RoleTitle = string.IsNullOrWhiteSpace(request.RoleTitle) ? null : request.RoleTitle.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.PreferredLanguage = normalizedLang;
        user.TimeZoneId = string.IsNullOrWhiteSpace(request.TimeZoneId) ? "Asia/Amman" : request.TimeZoneId.Trim();
        user.EmailNotificationsEnabled = request.EmailNotificationsEnabled;

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return Result<ProfileDto>.Failure(
                string.Join("; ", updateResult.Errors.Select(e => e.Description)),
                "identity_error",
                updateResult.Errors.Select(e => e.Description).ToList());
        }

        await _signInManager.RefreshSignInAsync(user);

        await _auditLogger.LogAsync(
            "Profile.Updated",
            "UserProfile",
            user.Id,
            oldValues,
            new
            {
                user.FullName,
                user.RoleTitle,
                user.PhoneNumber,
                user.PreferredLanguage,
                user.TimeZoneId,
                user.EmailNotificationsEnabled
            },
            cancellationToken: cancellationToken);

        return Result<ProfileDto>.Success(await MapProfileAsync(user));
    }

    public async Task<Result> UpdatePreferredLanguageAsync(string language, CancellationToken cancellationToken = default)
    {
        if (!_currentUser.IsAuthenticated || string.IsNullOrEmpty(_currentUser.UserId))
        {
            return Result.Success();
        }

        var user = await _userManager.FindByIdAsync(_currentUser.UserId);
        if (user is null)
        {
            return Result.Failure("User not found.", "not_found");
        }

        var normalized = SupportedLanguages.Contains(language) ? language.ToLowerInvariant() : "ar";
        if (string.Equals(user.PreferredLanguage, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Success();
        }

        var oldLang = user.PreferredLanguage;
        user.PreferredLanguage = normalized;
        var res = await _userManager.UpdateAsync(user);
        if (!res.Succeeded)
        {
            return Result.Failure("Could not update language preference.");
        }

        await _signInManager.RefreshSignInAsync(user);
        await _auditLogger.LogAsync(
            "Profile.LanguageChanged",
            "UserProfile",
            user.Id,
            new { PreferredLanguage = oldLang },
            new { PreferredLanguage = normalized },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            await _auditLogger.LogAsync(
                "Profile.PasswordChangeFailed",
                "UserProfile",
                user.Id,
                cancellationToken: cancellationToken);

            return Result.Failure(
                string.Join("; ", result.Errors.Select(e => e.Description)),
                "password_change_failed",
                result.Errors.Select(e => e.Description).ToList());
        }

        // Rotate security stamp so all other active cookies/sessions are invalidated immediately.
        await _userManager.UpdateSecurityStampAsync(user);
        await _signInManager.RefreshSignInAsync(user);

        await _auditLogger.LogAsync(
            "Profile.PasswordChanged",
            "UserProfile",
            user.Id,
            new { SecurityStampRotated = true },
            new { ChangedAtUtc = _dateTime.UtcNow },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result<string>> RequestEmailChangeAsync(RequestEmailChangeRequest request, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();

        var passwordValid = await _userManager.CheckPasswordAsync(user, request.CurrentPassword);
        if (!passwordValid)
        {
            return Result<string>.Failure("Current password is incorrect.", "invalid_password");
        }

        var newEmail = request.NewEmail.Trim();
        if (string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase))
        {
            return Result<string>.Failure("The new email must be different from your current email.", "same_email");
        }

        var existing = await _userManager.FindByEmailAsync(newEmail);
        if (existing is not null && existing.Id != user.Id)
        {
            return Result<string>.Failure("This email address is already in use.", "email_taken");
        }

        // Generate 6-digit OTP and persist ONLY its SHA-256 hash in the database.
        var code = RandomNumberGenerator.GetInt32(100000, 999999).ToString();
        user.PendingEmail = newEmail;
        user.PendingEmailTokenHash = HashToken(code);
        user.PendingEmailExpiresAtUtc = _dateTime.UtcNow.AddMinutes(15);

        await _userManager.UpdateAsync(user);

        await _auditLogger.LogAsync(
            "Profile.EmailChangeRequested",
            "UserProfile",
            user.Id,
            new { Email = user.Email },
            new { PendingEmail = newEmail, SecurityNoticeSentToPreviousEmail = true },
            cancellationToken: cancellationToken);

        return Result<string>.Success(code);
    }

    public async Task<Result> ConfirmEmailChangeAsync(ConfirmEmailChangeRequest request, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();

        if (string.IsNullOrWhiteSpace(user.PendingEmail)
            || string.IsNullOrWhiteSpace(user.PendingEmailTokenHash)
            || !user.PendingEmailExpiresAtUtc.HasValue
            || user.PendingEmailExpiresAtUtc.Value < _dateTime.UtcNow)
        {
            return Result.Failure("No active email verification request found or code expired.", "code_expired");
        }

        var submittedHash = Encoding.UTF8.GetBytes(HashToken(request.VerificationCode.Trim()));
        var storedHash = Encoding.UTF8.GetBytes(user.PendingEmailTokenHash);

        if (submittedHash.Length != storedHash.Length
            || !CryptographicOperations.FixedTimeEquals(submittedHash, storedHash))
        {
            return Result.Failure("Invalid verification code.", "invalid_code");
        }

        var oldEmail = user.Email;
        var newEmail = user.PendingEmail;

        user.Email = newEmail;
        user.UserName = newEmail;
        user.EmailConfirmed = true;
        user.PendingEmail = null;
        user.PendingEmailTokenHash = null;
        user.PendingEmailExpiresAtUtc = null;

        var updateRes = await _userManager.UpdateAsync(user);
        if (!updateRes.Succeeded)
        {
            return Result.Failure(string.Join("; ", updateRes.Errors.Select(e => e.Description)));
        }

        await _userManager.UpdateSecurityStampAsync(user);
        await _signInManager.RefreshSignInAsync(user);

        await _auditLogger.LogAsync(
            "Profile.EmailChanged",
            "UserProfile",
            user.Id,
            new { Email = oldEmail },
            new { Email = newEmail },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result<Guid>> UploadAvatarAsync(FileUploadDescriptor file, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        var previousAvatarId = user.AvatarFileId;

        var storedFile = await _fileStorage.SaveValidatedImageAsync(
            file,
            user.Id,
            "UserAvatar",
            user.Id,
            MaxAvatarBytes,
            cancellationToken);

        user.AvatarFileId = storedFile.Id;
        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await _fileStorage.SoftDeleteAsync(storedFile.Id, cancellationToken);
            return Result<Guid>.Failure("Failed to attach avatar to user profile.");
        }

        if (previousAvatarId.HasValue)
        {
            await _fileStorage.SoftDeleteAsync(previousAvatarId.Value, cancellationToken);
        }

        await _auditLogger.LogAsync(
            "Profile.AvatarUploaded",
            "UserProfile",
            user.Id,
            new { AvatarFileId = previousAvatarId },
            new { AvatarFileId = storedFile.Id, storedFile.ContentType, storedFile.SizeBytes },
            cancellationToken: cancellationToken);

        return Result<Guid>.Success(storedFile.Id);
    }

    public async Task<Result> RemoveAvatarAsync(CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        if (!user.AvatarFileId.HasValue)
        {
            return Result.Success();
        }

        var oldAvatarId = user.AvatarFileId.Value;
        user.AvatarFileId = null;
        await _userManager.UpdateAsync(user);
        await _fileStorage.SoftDeleteAsync(oldAvatarId, cancellationToken);

        await _auditLogger.LogAsync(
            "Profile.AvatarRemoved",
            "UserProfile",
            user.Id,
            new { AvatarFileId = oldAvatarId },
            new { AvatarFileId = (Guid?)null },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<MfaSetupDto> GetMfaSetupAsync(CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            key = await _userManager.GetAuthenticatorKeyAsync(user) ?? string.Empty;
        }

        var uri = $"otpauth://totp/{UrlEncoder.Default.Encode("PhysioFlow")}:{UrlEncoder.Default.Encode(user.Email ?? user.UserName ?? "user")}?secret={key}&issuer={UrlEncoder.Default.Encode("PhysioFlow")}&digits=6";
        var recoveryLeft = await _userManager.CountRecoveryCodesAsync(user);

        return new MfaSetupDto(
            await _userManager.GetTwoFactorEnabledAsync(user),
            FormatKey(key),
            uri,
            recoveryLeft);
    }

    public async Task<Result<IReadOnlyList<string>>> EnableMfaAsync(VerifyMfaRequest request, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        var cleanedCode = request.Code.Replace(" ", string.Empty).Replace("-", string.Empty);

        var isValid = await _userManager.VerifyTwoFactorTokenAsync(
            user,
            _userManager.Options.Tokens.AuthenticatorTokenProvider,
            cleanedCode);

        if (!isValid)
        {
            return Result<IReadOnlyList<string>>.Failure("Verification code is invalid.", "invalid_mfa_code");
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        var recoveryCodes = (await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))?.ToList() ?? [];

        await _auditLogger.LogAsync(
            "Profile.MfaEnabled",
            "UserProfile",
            user.Id,
            new { TwoFactorEnabled = false },
            new { TwoFactorEnabled = true },
            cancellationToken: cancellationToken);

        return Result<IReadOnlyList<string>>.Success(recoveryCodes);
    }

    public async Task<Result> DisableMfaAsync(string currentPassword, CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        if (!await _userManager.CheckPasswordAsync(user, currentPassword))
        {
            return Result.Failure("Current password is incorrect.", "invalid_password");
        }

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);

        await _auditLogger.LogAsync(
            "Profile.MfaDisabled",
            "UserProfile",
            user.Id,
            new { TwoFactorEnabled = true },
            new { TwoFactorEnabled = false },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RevokeOtherSessionsAsync(CancellationToken cancellationToken = default)
    {
        var user = await RequireCurrentUserAsync();
        await _userManager.UpdateSecurityStampAsync(user);
        await _signInManager.RefreshSignInAsync(user);

        await _auditLogger.LogAsync(
            "Profile.OtherSessionsRevoked",
            "UserProfile",
            user.Id,
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    private async Task<ApplicationUser> RequireCurrentUserAsync()
    {
        if (!_currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(_currentUser.UserId))
        {
            throw new ForbiddenAccessException();
        }

        var user = await _userManager.FindByIdAsync(_currentUser.UserId);
        return user ?? throw new NotFoundException(nameof(ApplicationUser), _currentUser.UserId);
    }

    private async Task<ProfileDto> MapProfileAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var primaryRole = roles.FirstOrDefault() ?? ClinicRoles.Receptionist;
        var permissions = Permissions.GetDefaultPermissionsForRole(primaryRole);
        var recoveryLeft = await _userManager.CountRecoveryCodesAsync(user);

        return new ProfileDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PendingEmail,
            user.PhoneNumber,
            user.RoleTitle,
            primaryRole,
            permissions,
            string.IsNullOrWhiteSpace(user.PreferredLanguage) ? "ar" : user.PreferredLanguage,
            string.IsNullOrWhiteSpace(user.TimeZoneId) ? "Asia/Amman" : user.TimeZoneId,
            user.EmailNotificationsEnabled,
            user.AvatarFileId,
            user.TwoFactorEnabled,
            recoveryLeft,
            user.ConcurrencyStamp ?? string.Empty,
            new DateTimeOffset(DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc)));
    }

    private static string HashToken(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string FormatKey(string unformattedKey)
    {
        var result = new StringBuilder();
        for (var i = 0; i < unformattedKey.Length; i += 4)
        {
            if (i > 0)
            {
                result.Append(' ');
            }
            var len = Math.Min(4, unformattedKey.Length - i);
            result.Append(unformattedKey.AsSpan(i, len));
        }
        return result.ToString().ToLowerInvariant();
    }
}
