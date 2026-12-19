using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Features.Clients;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.Patients.Read)]
public sealed class ClientsController : Controller
{
    private readonly IClientService _clientService;
    private readonly IDateTimeProvider _dateTime;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public ClientsController(
        IClientService clientService,
        IDateTimeProvider dateTime,
        IStringLocalizer<SharedResource> localizer)
    {
        _clientService = clientService;
        _dateTime = dateTime;
        _localizer = localizer;
    }

    public async Task<IActionResult> Index(string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        ViewBag.CurrentSearch = search?.Trim();
        var paged = await _clientService.GetClientsAsync(search, page, 25, cancellationToken);
        return View(paged);
    }

    public async Task<IActionResult> Details(int? id, CancellationToken cancellationToken)
    {
        if (id is null)
        {
            return NotFound();
        }

        var client = await _clientService.GetClientDetailsAsync(id.Value, cancellationToken);
        if (client is null)
        {
            return NotFound();
        }

        return View(client);
    }

    [Authorize(Policy = Permissions.Patients.Write)]
    public IActionResult Create()
    {
        var defaultDob = _dateTime.TodayUtc.AddYears(-28).ToDateTime(TimeOnly.MinValue);
        return View(new CreateClientRequest { DateOfBirth = defaultDob });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Patients.Write)]
    public async Task<IActionResult> Create(CreateClientRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var result = await _clientService.CreateClientAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Patients_CreatedSuccess"].Value;
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [Authorize(Policy = Permissions.Patients.Write)]
    public async Task<IActionResult> Edit(int? id, CancellationToken cancellationToken)
    {
        if (id is null)
        {
            return NotFound();
        }

        var model = await _clientService.GetClientForEditAsync(id.Value, cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Patients.Write)]
    public async Task<IActionResult> Edit(int id, UpdateClientRequest request, CancellationToken cancellationToken)
    {
        if (id != request.Id)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            return View(request);
        }

        var result = await _clientService.UpdateClientAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value);
            return View(request);
        }

        TempData["SuccessMessage"] = _localizer["Patients_UpdatedSuccess"].Value;
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Patients.Write)]
    public async Task<IActionResult> QuickEdit(
        int id,
        string fullName,
        string phone,
        string? occupation,
        string? nationalId,
        string? notes,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var result = await _clientService.QuickUpdateClientAsync(
            new QuickUpdateClientRequest(id, fullName, phone, occupation, nationalId, notes),
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Patients_UpdatedSuccess"].Value;
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Patients.Delete)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _clientService.SoftDeleteClientAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Patients_DeletedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index));
    }
}
