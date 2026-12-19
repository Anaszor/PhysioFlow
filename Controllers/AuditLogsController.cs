using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PhysioFlow.Application.Features.AuditLogs;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.AuditLogs.View)]
public sealed class AuditLogsController : Controller
{
    private readonly IAuditLogService _auditLogService;

    public AuditLogsController(IAuditLogService auditLogService)
    {
        _auditLogService = auditLogService;
    }

    public async Task<IActionResult> Index(string? actionFilter, string? entityType, int page = 1, CancellationToken cancellationToken = default)
    {
        ViewBag.ActionFilter = actionFilter;
        ViewBag.EntityType = entityType;
        var logs = await _auditLogService.GetAuditLogsAsync(actionFilter, entityType, page, 50, cancellationToken);
        return View(logs);
    }
}
