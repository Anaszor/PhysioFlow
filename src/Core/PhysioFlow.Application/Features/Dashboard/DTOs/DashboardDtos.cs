namespace PhysioFlow.Application.Features.Dashboard;

public sealed record DashboardAppointmentDto(
    int Id,
    int ClientId,
    string ClientName,
    string? ClientPhone,
    string TherapistName,
    string TherapistColorTag,
    DateTime AppointmentDate,
    string StartTime,
    string EndTime,
    int? SessionNumber,
    string Status);

public sealed record DashboardPlanDto(
    int Id,
    int ClientId,
    string Title,
    string ClientName,
    int CompletedSessions,
    int TotalSessions,
    int ProgressPercentage,
    string Frequency);

public sealed record DashboardTherapistDto(
    int Id,
    string FullName,
    string Title,
    string Specialization,
    string ColorTag);

public sealed record DashboardDto(
    int TotalClientsCount,
    int TodayAppointmentsCount,
    int ActivePlansCount,
    int CompletedSessionsThisWeek,
    IReadOnlyList<DashboardAppointmentDto> TodayAppointments,
    IReadOnlyList<DashboardPlanDto> ActivePlans,
    IReadOnlyList<DashboardTherapistDto> Therapists);

public interface IDashboardService
{
    Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default);
}
