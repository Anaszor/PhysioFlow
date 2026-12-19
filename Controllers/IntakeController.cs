using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Features.Intake;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.Intake.Write)]
public sealed class IntakeController : Controller
{
    private readonly IIntakeService _intakeService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public IntakeController(
        IIntakeService intakeService,
        IStringLocalizer<SharedResource> localizer)
    {
        _intakeService = intakeService;
        _localizer = localizer;
    }

    public async Task<IActionResult> New(int? clientId, CancellationToken cancellationToken)
    {
        var model = await _intakeService.GetNewIntakePageAsync(clientId, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> New(CreateIntakeRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var pageData = await _intakeService.GetNewIntakePageAsync(request.ExistingClientId, cancellationToken);
            request.ClientsList = pageData.ClientsList;
            return View(request);
        }

        var result = await _intakeService.CreateIntakeAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            var pageData = await _intakeService.GetNewIntakePageAsync(request.ExistingClientId, cancellationToken);
            request.ClientsList = pageData.ClientsList;
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Intake_CreatedSuccess"].Value;
        return RedirectToAction("Details", "Clients", new { id = result.Value });
    }
}
