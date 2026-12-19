using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using PhysioClinic.Models;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Features.Profile;

namespace PhysioClinic.Controllers;

public sealed class HomeController : Controller
{
    private readonly ICurrentUser _currentUser;
    private readonly IProfileService _profileService;

    public HomeController(ICurrentUser currentUser, IProfileService profileService)
    {
        _currentUser = currentUser;
        _profileService = profileService;
    }

    public IActionResult Index()
    {
        return RedirectToAction("Index", "Dashboard");
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetLanguage(string culture, string? returnUrl, CancellationToken cancellationToken)
    {
        var normalized = string.Equals(culture, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";

        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(normalized)),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = false,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps
            });

        if (_currentUser.IsAuthenticated)
        {
            await _profileService.UpdatePreferredLanguageAsync(normalized, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(string? correlationId = null)
    {
        return View(new ErrorViewModel
        {
            RequestId = correlationId ?? Activity.Current?.Id ?? HttpContext.TraceIdentifier
        });
    }
}
