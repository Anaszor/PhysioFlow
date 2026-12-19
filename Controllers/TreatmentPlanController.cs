using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Features.TreatmentPlans;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.TreatmentPlans.Read)]
public sealed class TreatmentPlanController : Controller
{
    private readonly ITreatmentPlanService _treatmentPlanService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public TreatmentPlanController(
        ITreatmentPlanService treatmentPlanService,
        IStringLocalizer<SharedResource> localizer)
    {
        _treatmentPlanService = treatmentPlanService;
        _localizer = localizer;
    }

    public async Task<IActionResult> Index(string? status, int page = 1, CancellationToken cancellationToken = default)
    {
        ViewBag.CurrentStatus = status;
        var paged = await _treatmentPlanService.GetPlansAsync(status, page, 24, cancellationToken);
        return View(paged);
    }

    [Authorize(Policy = Permissions.TreatmentPlans.Write)]
    public async Task<IActionResult> Create(int? clientId, int? consultationId, CancellationToken cancellationToken)
    {
        var model = await _treatmentPlanService.GetCreatePageAsync(clientId, consultationId, cancellationToken);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.TreatmentPlans.Write)]
    public async Task<IActionResult> Create(CreateTreatmentPlanRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            var pageData = await _treatmentPlanService.GetCreatePageAsync(request.ClientId, request.ConsultationId, cancellationToken);
            request.Clients = pageData.Clients;
            request.Therapists = pageData.Therapists;
            return View(request);
        }

        var result = await _treatmentPlanService.CreatePlanAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            var pageData = await _treatmentPlanService.GetCreatePageAsync(request.ClientId, request.ConsultationId, cancellationToken);
            request.Clients = pageData.Clients;
            request.Therapists = pageData.Therapists;
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Plans_CreatedSuccess"].Value;
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    public async Task<IActionResult> Details(int? id, CancellationToken cancellationToken)
    {
        if (id is null)
        {
            return NotFound();
        }

        var plan = await _treatmentPlanService.GetPlanDetailsAsync(id.Value, cancellationToken);
        if (plan is null)
        {
            return NotFound();
        }

        return View(plan);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.TreatmentPlans.Write)]
    public async Task<IActionResult> IncrementSession(int id, string? concurrencyStamp, CancellationToken cancellationToken)
    {
        var result = await _treatmentPlanService.IncrementSessionAsync(id, concurrencyStamp, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Plans_SessionIncremented"].Value;
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
