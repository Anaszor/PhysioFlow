using System.ComponentModel.DataAnnotations;
using PhysioFlow.Application.Common.Models;

namespace PhysioFlow.Application.Features.Appointments;

public sealed record TherapistOptionDto(int Id, string FullName, string Title, string Specialization, string ColorTag);
public sealed record ClientOptionDto(int Id, string FullName, string Phone);
public sealed record ActivePlanOptionDto(int Id, int ClientId, string Title, string ClientName, int CompletedSessions, int TotalSessions);

public sealed record TimeslotDto(
    string Time,
    string EndTime,
    string DisplayTime,
    string Period,
    bool IsAvailable,
    string? BookedByClientName = null,
    int? AppointmentId = null,
    int? ClientId = null,
    string? ClientPhone = null,
    string? TherapistName = null,
    string? Status = null,
    string? SessionType = null);

public sealed record AppointmentItemDto(
    int Id,
    int ClientId,
    string ClientName,
    string? ClientPhone,
    string? ClientOccupation,
    string? ClientNationalId,
    string? ClientNotes,
    int TherapistId,
    string TherapistName,
    string TherapistTitle,
    string TherapistSpecialization,
    string TherapistColorTag,
    int? TreatmentPlanId,
    string? TreatmentPlanTitle,
    int? PlanCompletedSessions,
    int? PlanTotalSessions,
    DateTime AppointmentDate,
    string StartTime,
    string EndTime,
    int? SessionNumber,
    string Status,
    string? SessionNotes,
    int? PainLevelAfter,
    string? TechniquesUsed,
    string? PatientResponse,
    string? ClinicalNotes,
    string? NextSessionPlan,
    string? SignatureUrl,
    string? CompletedByDoctorName,
    string ConcurrencyStamp);

public sealed record AppointmentsScheduleDto(
    DateTime SelectedDate,
    int? SelectedTherapistId,
    PagedResult<AppointmentItemDto> Appointments,
    IReadOnlyList<TherapistOptionDto> Therapists,
    IReadOnlyList<TimeslotDto> TimelineSlots,
    IReadOnlyList<ClientOptionDto> ActiveClients,
    IReadOnlyList<ActivePlanOptionDto> ActivePlans);

public sealed class BookingPageDto
{
    public int? ClientId { get; set; }
    public int? TherapistId { get; set; }
    public int? TreatmentPlanId { get; set; }
    public DateTime SelectedDate { get; set; }
    public string? SelectedTime { get; set; }
    public int DurationMinutes { get; set; } = 60;
    public string? CustomStartTime { get; set; }
    public string? CustomEndTime { get; set; }
    public string? Notes { get; set; }

    public IReadOnlyList<ClientOptionDto> Clients { get; set; } = [];
    public IReadOnlyList<TherapistOptionDto> Therapists { get; set; } = [];
    public IReadOnlyList<ActivePlanOptionDto> ActivePlans { get; set; } = [];
    public IReadOnlyList<TimeslotDto> AvailableSlots { get; set; } = [];
}

public sealed record BookAppointmentResultDto(
    int AppointmentId,
    DateTime AppointmentDate,
    int TherapistId,
    string StartTime,
    string EndTime,
    string ClientName,
    bool OutboxQueued);

public sealed record QuickBookRequest(
    int ClientId,
    int TherapistId,
    DateTime AppointmentDate,
    string StartTime,
    string? EndTime,
    int? TreatmentPlanId,
    string? Notes);

public sealed record CompleteSessionRequest(
    int Id,
    int PainLevelAfter,
    string? TechniquesUsed,
    string? PatientResponse,
    string? ClinicalNotes,
    string? NextSessionPlan,
    string? PatientSignatureDataUri,
    string? ConcurrencyStamp);

public sealed record UpdateAppointmentRequest(
    int Id,
    DateTime AppointmentDate,
    string StartTime,
    string EndTime,
    int TherapistId,
    string? Notes,
    string? ConcurrencyStamp);

public sealed record SessionReportDto(
    int Id,
    DateTime AppointmentDate,
    string StartTime,
    string EndTime,
    int? SessionNumber,
    string Status,
    int? PainLevelAfter,
    string? TechniquesUsed,
    string? PatientResponse,
    string? ClinicalNotes,
    string? NextSessionPlan,
    string? SignatureUrl,
    string? CompletedByDoctorName,
    int ClientId,
    string ClientName,
    string? ClientPhone,
    int ClientAge,
    string ClientGender,
    string? ClientOccupation,
    string TherapistName,
    string TherapistTitle,
    string? PlanTitle,
    int? PlanCompletedSessions,
    int? PlanTotalSessions,
    DateTimeOffset GeneratedAtUtc);

public sealed record UpcomingAlertItemDto(
    int Id,
    string ClientName,
    string? Phone,
    string TherapistName,
    string TherapistTitle,
    string TherapistColor,
    string StartTime,
    string EndTime,
    string Status,
    string SessionType,
    int MinutesUntil,
    string StatusText);

public sealed record UpcomingAlertsDto(
    string ServerTime,
    int ImminentCount,
    int WaitingCount,
    IReadOnlyList<UpcomingAlertItemDto> Imminent,
    IReadOnlyList<UpcomingAlertItemDto> Waiting,
    IReadOnlyList<UpcomingAlertItemDto> UpcomingToday);

public interface IAppointmentService
{
    Task<AppointmentsScheduleDto> GetScheduleAsync(DateTime? date, int? therapistId, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<BookingPageDto> GetBookingPageAsync(int? clientId, int? therapistId, DateTime? date, int duration = 60, CancellationToken cancellationToken = default);
    Task<Result<BookAppointmentResultDto>> BookAppointmentAsync(BookingPageDto request, CancellationToken cancellationToken = default);
    Task<Result<DateTime>> QuickBookAsync(QuickBookRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TimeslotDto>> GetTherapistSlotsAsync(int therapistId, DateTime date, int duration = 60, CancellationToken cancellationToken = default);
    Task<UpcomingAlertsDto> GetUpcomingAlertsAsync(CancellationToken cancellationToken = default);
    Task<Result<DateTime>> ConfirmAttendanceAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<DateTime>> CompleteSessionAsync(CompleteSessionRequest request, CancellationToken cancellationToken = default);
    Task<SessionReportDto?> GetSessionReportAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<DateTime>> CancelAppointmentAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<DateTime>> UpdateAppointmentAsync(UpdateAppointmentRequest request, CancellationToken cancellationToken = default);
    Task<Result<(DateTime Date, string ClientName)>> SoftDeleteAppointmentAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<string>> QueueReminderAsync(int id, CancellationToken cancellationToken = default);
}
