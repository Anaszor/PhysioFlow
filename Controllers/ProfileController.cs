using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Features.Profile;

namespace PhysioClinic.Controllers;

[Authorize]
public sealed class ProfileController : Controller
{
    private readonly IProfileService _profileService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ProfileController(IProfileService profileService, IStringLocalizer<SharedResource> localizer)
    {
        _profileService = profileService;
        _localizer = localizer;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var profile = await _profileService.GetMyProfileAsync(cancellationToken);
        var mfa = await _profileService.GetMfaSetupAsync(cancellationToken);
        ViewBag.MfaSetup = mfa;
        return View(profile);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = _localizer["Error_ValidationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var result = await _profileService.UpdateMyProfileAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var lang = string.Equals(request.PreferredLanguage, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(lang)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = false,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps
            });

        TempData["SuccessMessage"] = _localizer["Profile_UpdatedSuccess"].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = _localizer["Error_ValidationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var result = await _profileService.ChangePasswordAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Profile_PasswordChangedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestEmailChange(RequestEmailChangeRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = _localizer["Error_ValidationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var result = await _profileService.RequestEmailChangeAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["PendingEmailCode"] = result.Value;
            TempData["SuccessMessage"] = _localizer["Profile_EmailChangeRequested"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmEmailChange(ConfirmEmailChangeRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = _localizer["Error_ValidationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var result = await _profileService.ConfirmEmailChangeAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Profile_EmailConfirmedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadAvatar(IFormFile? avatarFile, CancellationToken cancellationToken)
    {
        if (avatarFile is null || avatarFile.Length == 0)
        {
            TempData["ErrorMessage"] = _localizer["Profile_AvatarRequired"].Value;
            return RedirectToAction(nameof(Index));
        }

        await using var stream = avatarFile.OpenReadStream();
        var descriptor = new FileUploadDescriptor(
            avatarFile.FileName,
            avatarFile.ContentType,
            avatarFile.Length,
            stream);

        var result = await _profileService.UploadAvatarAsync(descriptor, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Profile_AvatarUpdatedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveAvatar(CancellationToken cancellationToken)
    {
        var result = await _profileService.RemoveAvatarAsync(cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Profile_AvatarRemovedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnableMfa(VerifyMfaRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = _localizer["Error_ValidationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var result = await _profileService.EnableMfaAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["RecoveryCodes"] = string.Join(" | ", result.Value ?? []);
            TempData["SuccessMessage"] = _localizer["Profile_MfaEnabledSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableMfa(string currentPassword, CancellationToken cancellationToken)
    {
        var result = await _profileService.DisableMfaAsync(currentPassword, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Profile_MfaDisabledSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeOtherSessions(CancellationToken cancellationToken)
    {
        var result = await _profileService.RevokeOtherSessionsAsync(cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Profile_SessionsRevokedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }
}
