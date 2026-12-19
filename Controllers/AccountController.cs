using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioClinic.ViewModels;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Features.Users;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Infrastructure.Identity;

namespace PhysioClinic.Controllers;

public sealed class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IUserManagementService _userManagementService;
    private readonly IAuditLogger _auditLogger;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IUserManagementService userManagementService,
        IAuditLogger auditLogger,
        IStringLocalizer<SharedResource> localizer)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _userManagementService = userManagementService;
        _auditLogger = auditLogger;
        _localizer = localizer;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Dashboard");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await _userManager.FindByEmailAsync(model.Email.Trim());
        if (user is null || !user.IsActive || user.IsDeleted)
        {
            await _auditLogger.LogAsync(
                "LoginFailed",
                "ApplicationUser",
                null,
                null,
                new { Email = model.Email.Trim(), Reason = "NotFoundOrInactive" },
                explicitUserEmail: model.Email.Trim(),
                cancellationToken: cancellationToken);

            ModelState.AddModelError(string.Empty, _localizer["Auth_InvalidCredentials"].Value);
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            user.UserName!,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var lang = string.Equals(user.PreferredLanguage, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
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

            await _auditLogger.LogAsync(
                "LoginSucceeded",
                "ApplicationUser",
                user.Id,
                null,
                new { user.Email, user.PreferredLanguage },
                explicitUserId: user.Id,
                explicitUserEmail: user.Email,
                cancellationToken: cancellationToken);

            var destination = !string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)
                ? model.ReturnUrl
                : Url.Action("Index", "Dashboard") ?? "/";

            Response.ContentType = "text/html; charset=utf-8";
            return LocalRedirect(destination);
        }

        if (result.IsLockedOut)
        {
            await _auditLogger.LogAsync(
                "LoginLockedOut",
                "ApplicationUser",
                user.Id,
                null,
                new { user.Email },
                explicitUserId: user.Id,
                explicitUserEmail: user.Email,
                cancellationToken: cancellationToken);

            ModelState.AddModelError(string.Empty, _localizer["Auth_LockedOut"].Value);
            return View(model);
        }

        await _auditLogger.LogAsync(
            "LoginFailed",
            "ApplicationUser",
            user.Id,
            null,
            new { user.Email, Reason = "InvalidPassword" },
            explicitUserId: user.Id,
            explicitUserEmail: user.Email,
            cancellationToken: cancellationToken);

        ModelState.AddModelError(string.Empty, _localizer["Auth_InvalidCredentials"].Value);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await _auditLogger.LogAsync("Logout", "ApplicationUser", cancellationToken: cancellationToken);
        await _signInManager.SignOutAsync();
        TempData["SuccessMessage"] = _localizer["Auth_LogoutSuccess"].Value;
        return RedirectToAction("Login", "Account");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        return View();
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> Users(int page = 1, CancellationToken cancellationToken = default)
    {
        var paged = await _userManagementService.GetStaffUsersAsync(page, 50, cancellationToken);
        return View(paged);
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> CreateUser(CancellationToken cancellationToken)
    {
        var model = await _userManagementService.GetCreateStaffPageAsync(cancellationToken);
        return View(model);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateUser(CreateStaffRequest model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var pageData = await _userManagementService.GetCreateStaffPageAsync(cancellationToken);
            model.Therapists = pageData.Therapists;
            return View(model);
        }

        var result = await _userManagementService.CreateStaffAsync(model, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            var pageData = await _userManagementService.GetCreateStaffPageAsync(cancellationToken);
            model.Therapists = pageData.Therapists;
            return View(model);
        }

        TempData["SuccessMessage"] = _localizer["Users_CreatedSuccess"].Value;
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Users.Manage)]
    public async Task<IActionResult> EditUser(string id, CancellationToken cancellationToken)
    {
        var model = await _userManagementService.GetEditStaffPageAsync(id, cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditUser(EditStaffRequest model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var pageData = await _userManagementService.GetEditStaffPageAsync(model.Id, cancellationToken);
            if (pageData is not null)
            {
                model.Therapists = pageData.Therapists;
            }
            return View(model);
        }

        var result = await _userManagementService.UpdateStaffAsync(model, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            var pageData = await _userManagementService.GetEditStaffPageAsync(model.Id, cancellationToken);
            if (pageData is not null)
            {
                model.Therapists = pageData.Therapists;
            }
            return View(model);
        }

        TempData["SuccessMessage"] = _localizer["Users_UpdatedSuccess"].Value;
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Manage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser(string id, CancellationToken cancellationToken)
    {
        var result = await _userManagementService.SoftDeleteStaffAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Users_DeletedSuccess"].Value;
        }

        return RedirectToAction(nameof(Users));
    }
}
