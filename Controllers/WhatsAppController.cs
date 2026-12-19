using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Features.WhatsApp;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.WhatsApp.View)]
public sealed class WhatsAppController : Controller
{
    private readonly IWhatsAppManagementService _whatsAppManagementService;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public WhatsAppController(
        IWhatsAppManagementService whatsAppManagementService,
        IWhatsAppService whatsAppService,
        IStringLocalizer<SharedResource> localizer)
    {
        _whatsAppManagementService = whatsAppManagementService;
        _whatsAppService = whatsAppService;
        _localizer = localizer;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var dto = await _whatsAppManagementService.GetPageAsync(cancellationToken);
        return View(dto);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.WhatsApp.Operate)]
    public async Task<IActionResult> Start(CancellationToken cancellationToken)
    {
        var started = await _whatsAppService.StartSessionAsync(cancellationToken);
        if (started)
        {
            TempData["SuccessMessage"] = _localizer["WhatsApp_SessionStarted"].Value;
        }
        else
        {
            TempData["ErrorMessage"] = _localizer["Error_OperationFailed"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.WhatsApp.Manage)]
    public async Task<IActionResult> SaveSettings(SaveWhatsAppSettingsRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["ErrorMessage"] = _localizer["Error_ValidationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        var result = await _whatsAppManagementService.SaveSettingsAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["WhatsApp_SettingsSaved"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.WhatsApp.Operate)]
    public async Task<IActionResult> RequestPairing(string? phoneNumber, CancellationToken cancellationToken)
    {
        var result = await _whatsAppService.RequestPairingCodeAsync(phoneNumber ?? string.Empty, cancellationToken);
        if (result.Success && !string.IsNullOrWhiteSpace(result.PairingCode))
        {
            TempData["PairingCode"] = result.PairingCode;
            TempData["SuccessMessage"] = _localizer["WhatsApp_PairingGenerated"].Value;
        }
        else
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.WhatsApp.Operate)]
    public async Task<IActionResult> SendTest(string phone, string message, CancellationToken cancellationToken)
    {
        var result = await _whatsAppService.SendTextMessageAsync(phone, message, cancellationToken);
        if (result.Success)
        {
            TempData["SuccessMessage"] = _localizer["WhatsApp_TestSent"].Value;
        }
        else
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.WhatsApp.Manage)]
    public async Task<IActionResult> RetryDeadLettered(CancellationToken cancellationToken)
    {
        var result = await _whatsAppManagementService.RetryDeadLetteredAsync(cancellationToken);
        if (result.Succeeded)
        {
            TempData["SuccessMessage"] = _localizer["WhatsApp_OutboxRetried"].Value;
        }
        else
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> LiveStatus(CancellationToken cancellationToken)
    {
        var status = await _whatsAppService.GetSessionStatusAsync(cancellationToken);
        string? qrCode = null;
        if (!status.IsReady)
        {
            qrCode = await _whatsAppService.GetQrCodeAsync(cancellationToken);
        }

        return Json(new
        {
            isReady = status.IsReady,
            status = status.Status,
            phone = status.Phone,
            pushName = status.PushName,
            errorMessage = status.ErrorMessage,
            qrCode
        });
    }
}
