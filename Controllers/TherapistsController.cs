using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Features.Therapists;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.Therapists.Read)]
public sealed class TherapistsController : Controller
{
    private readonly ITherapistService _therapistService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public TherapistsController(
        ITherapistService therapistService,
        IStringLocalizer<SharedResource> localizer)
    {
        _therapistService = therapistService;
        _localizer = localizer;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var therapists = await _therapistService.GetTherapistsAsync(cancellationToken);
        return View(therapists);
    }

    [Authorize(Policy = Permissions.Therapists.Manage)]
    public IActionResult Create()
    {
        return View(new UpsertTherapistRequest { ColorTag = "#0f766e", IsActive = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Therapists.Manage)]
    public async Task<IActionResult> Create(UpsertTherapistRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var result = await _therapistService.CreateTherapistAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Therapists_CreatedSuccess"].Value;
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = Permissions.Therapists.Manage)]
    public async Task<IActionResult> Edit(int? id, CancellationToken cancellationToken)
    {
        if (id is null)
        {
            return NotFound();
        }

        var model = await _therapistService.GetTherapistForEditAsync(id.Value, cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Therapists.Manage)]
    public async Task<IActionResult> Edit(int id, UpsertTherapistRequest request, CancellationToken cancellationToken)
    {
        if (id != request.Id)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var result = await _therapistService.UpdateTherapistAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Therapists_UpdatedSuccess"].Value;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Therapists.Manage)]
    public async Task<IActionResult> ToggleStatus(int id, CancellationToken cancellationToken)
    {
        var result = await _therapistService.ToggleStatusAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Therapists_StatusToggled"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Therapists.Manage)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _therapistService.RemoveOrDeactivateAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = result.Value.WasSoftDeleted
                ? _localizer["Therapists_DeletedSuccess"].Value
                : _localizer["Therapists_DeactivatedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }
}
