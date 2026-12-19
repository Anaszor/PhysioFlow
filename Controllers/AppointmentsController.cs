using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Application.Features.Appointments;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.Appointments.Read)]
public sealed class AppointmentsController : Controller
{
    private readonly IAppointmentService _appointmentService;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public AppointmentsController(
        IAppointmentService appointmentService,
        IStringLocalizer<SharedResource> localizer)
    {
        _appointmentService = appointmentService;
        _localizer = localizer;
    }

    public async Task<IActionResult> Index(DateTime? date, int? therapistId, int page = 1, CancellationToken cancellationToken = default)
    {
        var schedule = await _appointmentService.GetScheduleAsync(date, therapistId, page, 50, cancellationToken);
        return View(schedule);
    }

    [HttpGet]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> Book(int? clientId, int? therapistId, DateTime? date, int duration = 60, CancellationToken cancellationToken = default)
    {
        var dto = await _appointmentService.GetBookingPageAsync(clientId, therapistId, date, duration, cancellationToken);
        return View(dto);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> Book(BookingPageDto model, CancellationToken cancellationToken)
    {
        var result = await _appointmentService.BookAppointmentAsync(model, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Book), new { clientId = model.ClientId, therapistId = model.TherapistId, date = model.SelectedDate.ToString("yyyy-MM-dd") });
        }

        TempData["SuccessMessage"] = _localizer["Appointments_BookedSuccess"].Value;
        return RedirectToAction(nameof(Index), new { date = result.Value!.AppointmentDate.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> QuickBook(
        int clientId,
        int therapistId,
        DateTime appointmentDate,
        string startTime,
        string? endTime,
        int? treatmentPlanId,
        string? notes,
        CancellationToken cancellationToken)
    {
        var result = await _appointmentService.QuickBookAsync(
            new QuickBookRequest(clientId, therapistId, appointmentDate, startTime, endTime, treatmentPlanId, notes),
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Appointments_BookedSuccess"].Value;
        }

        return RedirectToAction(nameof(Index), new { date = appointmentDate.ToString("yyyy-MM-dd"), therapistId });
    }

    [HttpGet]
    public async Task<IActionResult> GetTherapistSlots(int therapistId, DateTime date, int duration = 60, CancellationToken cancellationToken = default)
    {
        var slots = await _appointmentService.GetTherapistSlotsAsync(therapistId, date, duration, cancellationToken);
        return Json(slots);
    }

    [HttpGet]
    public async Task<IActionResult> GetUpcomingAlerts(CancellationToken cancellationToken)
    {
        var alerts = await _appointmentService.GetUpcomingAlertsAsync(cancellationToken);
        return Json(alerts);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> QuickConfirmAttendance(int id, CancellationToken cancellationToken)
    {
        var result = await _appointmentService.ConfirmAttendanceAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            return BadRequest(new { success = false, error = result.ErrorMessage });
        }

        return Json(new { success = true });
    }

    [HttpGet]
    public async Task<IActionResult> SessionReport(int id, CancellationToken cancellationToken)
    {
        var report = await _appointmentService.GetSessionReportAsync(id, cancellationToken);
        if (report is null)
        {
            return NotFound();
        }

        return View(report);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Document)]
    public async Task<IActionResult> CompleteSession(
        int id,
        int painLevelAfter,
        string? techniquesUsed,
        string? patientResponse,
        string? clinicalNotes,
        string? nextSessionPlan,
        string? patientSignature,
        string? concurrencyStamp,
        CancellationToken cancellationToken)
    {
        var result = await _appointmentService.CompleteSessionAsync(
            new CompleteSessionRequest(
                id,
                painLevelAfter,
                techniquesUsed,
                patientResponse,
                clinicalNotes,
                nextSessionPlan,
                patientSignature,
                concurrencyStamp),
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = _localizer["Appointments_CompletedSuccess"].Value;
        return RedirectToAction(nameof(Index), new { date = result.Value.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> ConfirmAttendance(int id, CancellationToken cancellationToken)
    {
        var result = await _appointmentService.ConfirmAttendanceAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = _localizer["Appointments_ConfirmedSuccess"].Value;
        return RedirectToAction(nameof(Index), new { date = result.Value.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> CancelAppointment(int id, string? reason, CancellationToken cancellationToken)
    {
        var result = await _appointmentService.CancelAppointmentAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = _localizer["Appointments_CancelledSuccess"].Value;
        return RedirectToAction(nameof(Index), new { date = result.Value.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> SendReminder(int id, CancellationToken cancellationToken)
    {
        var result = await _appointmentService.QueueReminderAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
        }
        else
        {
            TempData["SuccessMessage"] = _localizer["Appointments_ReminderQueued"].Value;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Book)]
    public async Task<IActionResult> Edit(
        int id,
        DateTime appointmentDate,
        string startTime,
        string endTime,
        int therapistId,
        string? notes,
        string? concurrencyStamp,
        CancellationToken cancellationToken)
    {
        var result = await _appointmentService.UpdateAppointmentAsync(
            new UpdateAppointmentRequest(id, appointmentDate, startTime, endTime, therapistId, notes, concurrencyStamp),
            cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Index), new { date = appointmentDate.ToString("yyyy-MM-dd") });
        }

        TempData["SuccessMessage"] = _localizer["Appointments_UpdatedSuccess"].Value;
        return RedirectToAction(nameof(Index), new { date = result.Value.ToString("yyyy-MM-dd") });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = Permissions.Appointments.Delete)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _appointmentService.SoftDeleteAppointmentAsync(id, cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? _localizer["Error_OperationFailed"].Value;
            return RedirectToAction(nameof(Index));
        }

        TempData["SuccessMessage"] = _localizer["Appointments_DeletedSuccess"].Value;
        return RedirectToAction(nameof(Index), new { date = result.Value.Date.ToString("yyyy-MM-dd") });
    }
}
