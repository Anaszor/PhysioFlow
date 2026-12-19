using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Features.Consultations;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.Consultations.Write)]
public sealed class ConsultationController : Controller
{
    private readonly IConsultationService _consultationService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ConsultationController(
        IConsultationService consultationService,
        IStringLocalizer<SharedResource> localizer)
    {
        _consultationService = consultationService;
        _localizer = localizer;
    }

    public async Task<IActionResult> Create(int? clientId, CancellationToken cancellationToken)
    {
        var model = await _consultationService.GetCreatePageAsync(clientId, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateConsultationRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var pageData = await _consultationService.GetCreatePageAsync(request.ClientId, cancellationToken);
            request.Clients = pageData.Clients;
            request.Therapists = pageData.Therapists;
            return View(request);
        }

        var result = await _consultationService.CreateConsultationAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            var pageData = await _consultationService.GetCreatePageAsync(request.ClientId, cancellationToken);
            request.Clients = pageData.Clients;
            request.Therapists = pageData.Therapists;
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Consultations_CreatedSuccess"].Value;
        return RedirectToAction("Create", "TreatmentPlan", new { clientId = request.ClientId, consultationId = result.Value });
    }
}
