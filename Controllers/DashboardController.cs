using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PhysioFlow.Application.Features.Dashboard;
using PhysioFlow.Domain.Enums;

namespace PhysioClinic.Controllers;

[Authorize(Policy = Permissions.Dashboard.View)]
public sealed class DashboardController : Controller
{
    private readonly IDashboardService _dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var dto = await _dashboardService.GetDashboardAsync(cancellationToken);
        return View(dto);
    }
}
