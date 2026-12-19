using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Appointments;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Domain.Exceptions;
using PhysioFlow.Infrastructure.Messaging;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.Services;

public sealed class AppointmentService : IAppointmentService
{
    private const long MaxSignatureBytes = 1024 * 1024; // 1 MB

    private readonly PhysioDbContext _db;
    private readonly IDateTimeProvider _dateTime;
    private readonly ICurrentUser _currentUser;
    private readonly IFileStorage _fileStorage;
    private readonly IAuditLogger _auditLogger;

    public AppointmentService(
        PhysioDbContext db,
        IDateTimeProvider dateTime,
        ICurrentUser currentUser,
        IFileStorage fileStorage,
        IAuditLogger auditLogger)
    {
        _db = db;
        _dateTime = dateTime;
        _currentUser = currentUser;
        _fileStorage = fileStorage;
        _auditLogger = auditLogger;
    }

    public async Task<AppointmentsScheduleDto> GetScheduleAsync(
        DateTime? date,
        int? therapistId,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var (safePage, safeSize) = PagedResult<AppointmentItemDto>.Normalize(page, pageSize);
        var selectedDate = (date ?? _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue)).Date;

        var effectiveTherapistId = therapistId;
        if (_currentUser.IsInRole(ClinicRoles.Doctor)
            && !_currentUser.HasPermission(Permissions.Appointments.ManageAll)
            && _currentUser.TherapistId.HasValue)
        {
            effectiveTherapistId = _currentUser.TherapistId.Value;
        }

        var query = _db.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentDate == selectedDate);

        if (effectiveTherapistId.HasValue)
        {
            query = query.Where(a => a.TherapistId == effectiveTherapistId.Value);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(a => a.StartTime)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(a => new AppointmentItemDto(
                a.Id,
                a.ClientId,
                a.Client != null ? a.Client.FullName : string.Empty,
                a.Client != null ? a.Client.Phone : null,
                a.Client != null ? a.Client.Occupation : null,
                a.Client != null ? a.Client.NationalId : null,
                a.Client != null ? a.Client.Notes : null,
                a.TherapistId,
                a.Therapist != null ? a.Therapist.FullName : string.Empty,
                a.Therapist != null ? a.Therapist.Title : string.Empty,
                a.Therapist != null ? a.Therapist.Specialization : string.Empty,
                a.Therapist != null ? a.Therapist.ColorTag : "#0f766e",
                a.TreatmentPlanId,
                a.TreatmentPlan != null ? a.TreatmentPlan.Title : null,
                a.TreatmentPlan != null ? a.TreatmentPlan.CompletedSessions : null,
                a.TreatmentPlan != null ? a.TreatmentPlan.TotalSessions : null,
                a.AppointmentDate,
                a.StartTime,
                a.EndTime,
                a.SessionNumber,
                a.Status,
                a.SessionNotes,
                a.PainLevelAfter,
                a.TechniquesUsed,
                a.PatientResponse,
                a.ClinicalNotes,
                a.NextSessionPlan,
                a.PatientSignatureFileId.HasValue ? $"/Files/{a.PatientSignatureFileId.Value}" : a.PatientSignature,
                a.CompletedByDoctorName,
                a.ConcurrencyStamp))
            .ToListAsync(cancellationToken);

        var therapists = await _db.Therapists
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new TherapistOptionDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        var timelineTherapistId = effectiveTherapistId ?? therapists.FirstOrDefault()?.Id ?? 0;
        var timelineSlots = await BuildSlotsAsync(timelineTherapistId, selectedDate, 60, cancellationToken);

        var activeClients = await _db.Clients
            .AsNoTracking()
            .OrderBy(c => c.FullName)
            .Take(PagedResult<ClientOptionDto>.MaxPageSize)
            .Select(c => new ClientOptionDto(c.Id, c.FullName, c.Phone))
            .ToListAsync(cancellationToken);

        var activePlans = await _db.TreatmentPlans
            .AsNoTracking()
            .Where(p => p.Status == "Active")
            .OrderByDescending(p => p.CreatedAtUtc)
            .Take(PagedResult<ActivePlanOptionDto>.MaxPageSize)
            .Select(p => new ActivePlanOptionDto(p.Id, p.ClientId, p.Title, p.Client != null ? p.Client.FullName : string.Empty, p.CompletedSessions, p.TotalSessions))
            .ToListAsync(cancellationToken);

        return new AppointmentsScheduleDto(
            selectedDate,
            effectiveTherapistId,
            new PagedResult<AppointmentItemDto>
            {
                Items = rows,
                Page = safePage,
                PageSize = safeSize,
                TotalCount = total
            },
            therapists,
            timelineSlots,
            activeClients,
            activePlans);
    }

    public async Task<BookingPageDto> GetBookingPageAsync(
        int? clientId,
        int? therapistId,
        DateTime? date,
        int duration = 60,
        CancellationToken cancellationToken = default)
    {
        var selectedDate = (date ?? _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue)).Date;
        var safeDuration = duration > 0 ? duration : 60;

        var therapists = await _db.Therapists
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new TherapistOptionDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        var targetTherapistId = therapistId ?? therapists.FirstOrDefault()?.Id ?? 0;
        var slots = await BuildSlotsAsync(targetTherapistId, selectedDate, safeDuration, cancellationToken);

        var clients = await _db.Clients
            .AsNoTracking()
            .OrderBy(c => c.FullName)
            .Take(PagedResult<ClientOptionDto>.MaxPageSize)
            .Select(c => new ClientOptionDto(c.Id, c.FullName, c.Phone))
            .ToListAsync(cancellationToken);

        var activePlans = await _db.TreatmentPlans
            .AsNoTracking()
            .Where(tp => tp.Status == "Active")
            .OrderByDescending(tp => tp.CreatedAtUtc)
            .Take(PagedResult<ActivePlanOptionDto>.MaxPageSize)
            .Select(tp => new ActivePlanOptionDto(
                tp.Id,
                tp.ClientId,
                tp.Title,
                tp.Client != null ? tp.Client.FullName : string.Empty,
                tp.CompletedSessions,
                tp.TotalSessions))
            .ToListAsync(cancellationToken);

        return new BookingPageDto
        {
            ClientId = clientId,
            TherapistId = targetTherapistId,
            SelectedDate = selectedDate,
            DurationMinutes = safeDuration,
            Clients = clients,
            Therapists = therapists,
            ActivePlans = activePlans,
            AvailableSlots = slots
        };
    }

    public async Task<Result<BookAppointmentResultDto>> BookAppointmentAsync(
        BookingPageDto request,
        CancellationToken cancellationToken = default)
    {
        var startTime = !string.IsNullOrWhiteSpace(request.CustomStartTime)
            ? request.CustomStartTime.Trim()
            : request.SelectedTime?.Trim();

        if (!request.ClientId.HasValue || !request.TherapistId.HasValue || string.IsNullOrWhiteSpace(startTime))
        {
            return Result<BookAppointmentResultDto>.Failure("Patient, therapist, and timeslot are required.");
        }

        var date = request.SelectedDate.Date;

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

        var isOccupied = await _db.Appointments.AnyAsync(
            a => a.TherapistId == request.TherapistId.Value
                 && a.AppointmentDate == date
                 && a.StartTime == startTime
                 && a.Status != AppointmentStatus.Cancelled,
            cancellationToken);

        if (isOccupied)
        {
            return Result<BookAppointmentResultDto>.Failure("This timeslot is already booked for the selected therapist.", "slot_occupied");
        }

        var endTime = !string.IsNullOrWhiteSpace(request.CustomEndTime)
            ? request.CustomEndTime.Trim()
            : ComputeEndTime(startTime, request.DurationMinutes > 0 ? request.DurationMinutes : 60);

        int? sessionNumber = null;
        if (request.TreatmentPlanId.HasValue)
        {
            var plan = await _db.TreatmentPlans
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.TreatmentPlanId.Value, cancellationToken);
            if (plan is not null)
            {
                sessionNumber = plan.CompletedSessions + 1;
            }
        }

        var clientName = await _db.Clients
            .AsNoTracking()
            .Where(c => c.Id == request.ClientId.Value)
            .Select(c => c.FullName)
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

        var appointment = new Appointment
        {
            ClientId = request.ClientId.Value,
            TherapistId = request.TherapistId.Value,
            TreatmentPlanId = request.TreatmentPlanId,
            AppointmentDate = date,
            StartTime = startTime,
            EndTime = endTime,
            SessionNumber = sessionNumber,
            Status = AppointmentStatus.Scheduled,
            SessionNotes = request.Notes?.Trim()
        };

        _db.Appointments.Add(appointment);
        await _db.SaveChangesAsync(cancellationToken);

        // Enqueue transactional Outbox notification inside the SAME DB transaction!
        EnqueueOutbox(OutboxMessageTypes.WhatsAppBookingConfirmation, appointment.Id, $"booking-{appointment.Id}");
        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.Booked",
            nameof(Appointment),
            appointment.Id.ToString(),
            newValues: new { appointment.ClientId, appointment.TherapistId, Date = date.ToString("yyyy-MM-dd"), startTime, endTime },
            cancellationToken: cancellationToken);

        return Result<BookAppointmentResultDto>.Success(new BookAppointmentResultDto(
            appointment.Id,
            date,
            appointment.TherapistId,
            startTime,
            endTime,
            clientName,
            true));
    }

    public async Task<Result<DateTime>> QuickBookAsync(QuickBookRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ClientId <= 0 || request.TherapistId <= 0 || string.IsNullOrWhiteSpace(request.StartTime))
        {
            return Result<DateTime>.Failure("Patient, therapist, and start time are required.");
        }

        var res = await BookAppointmentAsync(new BookingPageDto
        {
            ClientId = request.ClientId,
            TherapistId = request.TherapistId,
            SelectedDate = request.AppointmentDate,
            SelectedTime = request.StartTime,
            CustomEndTime = request.EndTime,
            TreatmentPlanId = request.TreatmentPlanId,
            Notes = request.Notes,
            DurationMinutes = 60
        }, cancellationToken);

        return res.Succeeded
            ? Result<DateTime>.Success(res.Value!.AppointmentDate)
            : Result<DateTime>.Failure(res.ErrorMessage ?? "Booking failed.", res.ErrorCode ?? "booking_error");
    }

    public Task<IReadOnlyList<TimeslotDto>> GetTherapistSlotsAsync(
        int therapistId,
        DateTime date,
        int duration = 60,
        CancellationToken cancellationToken = default) =>
        BuildSlotsAsync(therapistId, date.Date, duration > 0 ? duration : 60, cancellationToken);

    public async Task<UpcomingAlertsDto> GetUpcomingAlertsAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = _dateTime.UtcNow;
        var today = nowUtc.UtcDateTime.Date;
        var nowTime = nowUtc.UtcDateTime.TimeOfDay;

        var query = _db.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentDate == today
                        && (a.Status == AppointmentStatus.Scheduled || a.Status == AppointmentStatus.Confirmed));

        if (_currentUser.IsInRole(ClinicRoles.Doctor)
            && !_currentUser.HasPermission(Permissions.Appointments.ManageAll)
            && _currentUser.TherapistId.HasValue)
        {
            query = query.Where(a => a.TherapistId == _currentUser.TherapistId.Value);
        }

        var todayRows = await query
            .OrderBy(a => a.StartTime)
            .Select(a => new
            {
                a.Id,
                ClientName = a.Client != null ? a.Client.FullName : string.Empty,
                Phone = a.Client != null ? a.Client.Phone : null,
                TherapistName = a.Therapist != null ? a.Therapist.FullName : string.Empty,
                TherapistTitle = a.Therapist != null ? a.Therapist.Title : string.Empty,
                TherapistColor = a.Therapist != null ? a.Therapist.ColorTag : "#0f766e",
                a.StartTime,
                a.EndTime,
                a.Status,
                SessionType = a.TreatmentPlan != null ? a.TreatmentPlan.Title : "Initial Consultation"
            })
            .ToListAsync(cancellationToken);

        var imminent = new List<UpcomingAlertItemDto>();
        var waiting = new List<UpcomingAlertItemDto>();
        var upcomingToday = new List<UpcomingAlertItemDto>();

        foreach (var row in todayRows)
        {
            if (!TimeSpan.TryParse(row.StartTime, out var slotStart))
            {
                continue;
            }

            var diffMin = (int)Math.Round((slotStart - nowTime).TotalMinutes);
            var statusText = diffMin <= 0 ? "Now" : $"In {diffMin} min";

            var dto = new UpcomingAlertItemDto(
                row.Id,
                row.ClientName,
                row.Phone,
                row.TherapistName,
                row.TherapistTitle,
                row.TherapistColor,
                row.StartTime,
                row.EndTime,
                row.Status,
                row.SessionType,
                diffMin,
                statusText);

            if (row.Status == AppointmentStatus.Confirmed)
            {
                waiting.Add(dto);
            }
            else if (diffMin >= -15 && diffMin <= 45)
            {
                imminent.Add(dto);
            }
            else if (diffMin > 45)
            {
                upcomingToday.Add(dto);
            }
        }

        return new UpcomingAlertsDto(
            nowUtc.ToString("HH:mm 'UTC'"),
            imminent.Count,
            waiting.Count,
            imminent,
            waiting,
            upcomingToday);
    }

    public async Task<Result<DateTime>> ConfirmAttendanceAsync(int id, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appt is null)
        {
            throw new NotFoundException(nameof(Appointment), id);
        }

        appt.Status = AppointmentStatus.Confirmed;
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.ConfirmedAttendance",
            nameof(Appointment),
            id.ToString(),
            newValues: new { appt.Status },
            cancellationToken: cancellationToken);

        return Result<DateTime>.Success(appt.AppointmentDate);
    }

    public async Task<Result<DateTime>> CompleteSessionAsync(CompleteSessionRequest request, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments
            .Include(a => a.TreatmentPlan)
            .FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);

        if (appt is null)
        {
            throw new NotFoundException(nameof(Appointment), request.Id);
        }

        EnsureOwnership(appt);

        if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp)
            && !string.Equals(appt.ConcurrencyStamp, request.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

        var wasCompleted = appt.Status == AppointmentStatus.Completed;
        appt.Status = AppointmentStatus.Completed;
        appt.PainLevelAfter = Math.Clamp(request.PainLevelAfter, 1, 10);
        appt.TechniquesUsed = request.TechniquesUsed?.Trim();
        appt.PatientResponse = request.PatientResponse?.Trim();
        appt.ClinicalNotes = request.ClinicalNotes?.Trim();
        appt.NextSessionPlan = request.NextSessionPlan?.Trim();
        appt.SessionNotes = request.ClinicalNotes?.Trim();
        appt.CompletedByDoctorName = _currentUser.FullName ?? _currentUser.Email;

        if (!string.IsNullOrWhiteSpace(request.PatientSignatureDataUri)
            && request.PatientSignatureDataUri.StartsWith("data:image/png;base64,", StringComparison.OrdinalIgnoreCase))
        {
            var previousSigId = appt.PatientSignatureFileId;
            var stored = await _fileStorage.SaveValidatedDataUriPngAsync(
                request.PatientSignatureDataUri,
                _currentUser.UserId ?? "system",
                "PatientSignature",
                appt.Id.ToString(),
                MaxSignatureBytes,
                cancellationToken);

            appt.PatientSignatureFileId = stored.Id;
            appt.PatientSignature = null; // Never store raw Base64 in SQL

            if (previousSigId.HasValue)
            {
                await _fileStorage.SoftDeleteAsync(previousSigId.Value, cancellationToken);
            }
        }

        if (!wasCompleted && appt.TreatmentPlan is not null && appt.TreatmentPlan.CompletedSessions < appt.TreatmentPlan.TotalSessions)
        {
            appt.TreatmentPlan.CompletedSessions++;
            if (appt.TreatmentPlan.CompletedSessions >= appt.TreatmentPlan.TotalSessions)
            {
                appt.TreatmentPlan.Status = "Completed";
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.SessionCompleted",
            nameof(Appointment),
            appt.Id.ToString(),
            newValues: new { appt.Status, appt.PainLevelAfter, HasSignature = appt.PatientSignatureFileId.HasValue },
            cancellationToken: cancellationToken);

        return Result<DateTime>.Success(appt.AppointmentDate);
    }

    public async Task<SessionReportDto?> GetSessionReportAsync(int id, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Client)
            .Include(a => a.Therapist)
            .Include(a => a.TreatmentPlan)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

        if (appt is null)
        {
            return null;
        }

        EnsureOwnership(appt);

        return new SessionReportDto(
            appt.Id,
            appt.AppointmentDate,
            appt.StartTime,
            appt.EndTime,
            appt.SessionNumber,
            appt.Status,
            appt.PainLevelAfter,
            appt.TechniquesUsed,
            appt.PatientResponse,
            appt.ClinicalNotes ?? appt.SessionNotes,
            appt.NextSessionPlan,
            appt.PatientSignatureFileId.HasValue ? $"/Files/{appt.PatientSignatureFileId.Value}" : appt.PatientSignature,
            appt.CompletedByDoctorName,
            appt.ClientId,
            appt.Client?.FullName ?? string.Empty,
            appt.Client?.Phone,
            appt.Client?.CalculateAge(_dateTime.TodayUtc) ?? 0,
            appt.Client?.Gender ?? "Male",
            appt.Client?.Occupation,
            appt.Therapist?.FullName ?? string.Empty,
            appt.Therapist?.Title ?? string.Empty,
            appt.TreatmentPlan?.Title,
            appt.TreatmentPlan?.CompletedSessions,
            appt.TreatmentPlan?.TotalSessions,
            _dateTime.UtcNow);
    }

    public async Task<Result<DateTime>> CancelAppointmentAsync(int id, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (appt is null)
        {
            throw new NotFoundException(nameof(Appointment), id);
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

        appt.Status = AppointmentStatus.Cancelled;
        EnqueueOutbox(OutboxMessageTypes.WhatsAppAppointmentCancellation, appt.Id, $"cancel-{appt.Id}-{_dateTime.UtcNow.ToUnixTimeSeconds()}");

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.Cancelled",
            nameof(Appointment),
            id.ToString(),
            newValues: new { appt.Status },
            cancellationToken: cancellationToken);

        return Result<DateTime>.Success(appt.AppointmentDate);
    }

    public async Task<Result<DateTime>> UpdateAppointmentAsync(UpdateAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        if (appt is null)
        {
            throw new NotFoundException(nameof(Appointment), request.Id);
        }

        if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp)
            && !string.Equals(appt.ConcurrencyStamp, request.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        appt.AppointmentDate = request.AppointmentDate.Date;
        if (!string.IsNullOrWhiteSpace(request.StartTime)) appt.StartTime = request.StartTime.Trim();
        if (!string.IsNullOrWhiteSpace(request.EndTime)) appt.EndTime = request.EndTime.Trim();
        appt.TherapistId = request.TherapistId;
        if (request.Notes is not null) appt.SessionNotes = request.Notes.Trim();

        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.Updated",
            nameof(Appointment),
            appt.Id.ToString(),
            newValues: new { appt.AppointmentDate, appt.StartTime, appt.EndTime, appt.TherapistId },
            cancellationToken: cancellationToken);

        return Result<DateTime>.Success(appt.AppointmentDate);
    }

    public async Task<Result<(DateTime Date, string ClientName)>> SoftDeleteAppointmentAsync(int id, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments
            .Include(a => a.Client)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

        if (appt is null)
        {
            throw new NotFoundException(nameof(Appointment), id);
        }

        var date = appt.AppointmentDate;
        var clientName = appt.Client?.FullName ?? string.Empty;

        _db.Appointments.Remove(appt); // Interceptor converts to soft delete
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.SoftDeleted",
            nameof(Appointment),
            id.ToString(),
            oldValues: new { ClientName = clientName, Date = date.ToString("yyyy-MM-dd") },
            cancellationToken: cancellationToken);

        return Result<(DateTime, string)>.Success((date, clientName));
    }

    public async Task<Result<string>> QueueReminderAsync(int id, CancellationToken cancellationToken = default)
    {
        var appt = await _db.Appointments
            .AsNoTracking()
            .Include(a => a.Client)
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

        if (appt is null)
        {
            throw new NotFoundException(nameof(Appointment), id);
        }

        EnqueueOutbox(OutboxMessageTypes.WhatsAppAppointmentReminder, appt.Id, $"reminder-{appt.Id}-{_dateTime.UtcNow.ToUnixTimeSeconds()}");
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Appointment.ReminderQueued",
            nameof(Appointment),
            id.ToString(),
            cancellationToken: cancellationToken);

        return Result<string>.Success(appt.Client?.FullName ?? string.Empty);
    }

    private void EnsureOwnership(Appointment appointment)
    {
        if (_currentUser.IsInRole(ClinicRoles.Doctor)
            && !_currentUser.HasPermission(Permissions.Appointments.ManageAll)
            && _currentUser.TherapistId.HasValue
            && appointment.TherapistId != _currentUser.TherapistId.Value)
        {
            throw new ForbiddenAccessException("Doctors can only access or document appointments assigned to them.");
        }
    }

    private void EnqueueOutbox(string type, int appointmentId, string idempotencyKey)
    {
        var nowUtc = _dateTime.UtcNow;
        _db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.NewGuid(),
            Type = type,
            PayloadJson = JsonSerializer.Serialize(new AppointmentNotificationPayload(appointmentId)),
            IdempotencyKey = idempotencyKey,
            Status = OutboxStatus.Pending,
            RetryCount = 0,
            MaxRetries = 5,
            NextAttemptAtUtc = nowUtc,
            CreatedAtUtc = nowUtc
        });
    }

    private async Task<IReadOnlyList<TimeslotDto>> BuildSlotsAsync(
        int therapistId,
        DateTime date,
        int durationMinutes,
        CancellationToken cancellationToken)
    {
        var rawSlots = GenerateStandardSlots(durationMinutes);
        var booked = await _db.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentDate == date
                        && a.Status != AppointmentStatus.Cancelled
                        && (therapistId == 0 || a.TherapistId == therapistId))
            .Select(a => new
            {
                a.Id,
                a.StartTime,
                a.ClientId,
                ClientName = a.Client != null ? a.Client.FullName : null,
                ClientPhone = a.Client != null ? a.Client.Phone : null,
                TherapistName = a.Therapist != null ? a.Therapist.FullName : null,
                a.Status,
                PlanTitle = a.TreatmentPlan != null ? a.TreatmentPlan.Title : null
            })
            .ToListAsync(cancellationToken);

        return rawSlots.Select(slot =>
        {
            var existing = booked.FirstOrDefault(b => b.StartTime == slot.Start);
            return new TimeslotDto(
                slot.Start,
                slot.End,
                $"{slot.Start} – {slot.End}",
                slot.Period,
                existing is null,
                existing?.ClientName,
                existing?.Id,
                existing?.ClientId,
                existing?.ClientPhone,
                existing?.TherapistName,
                existing?.Status,
                existing?.PlanTitle);
        }).ToList();
    }

    private static List<(string Start, string End, string Period)> GenerateStandardSlots(int durationMinutes)
    {
        var slots = new List<(string, string, string)>();
        var dur = durationMinutes > 0 ? durationMinutes : 60;

        void AddRange(TimeSpan from, TimeSpan to, string period)
        {
            var cur = from;
            while (cur.Add(TimeSpan.FromMinutes(dur)) <= to)
            {
                var end = cur.Add(TimeSpan.FromMinutes(dur));
                slots.Add((cur.ToString(@"hh\:mm"), end.ToString(@"hh\:mm"), period));
                cur = end;
            }
        }

        AddRange(new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0), "Morning");
        AddRange(new TimeSpan(13, 0, 0), new TimeSpan(16, 0, 0), "Afternoon");
        AddRange(new TimeSpan(16, 0, 0), new TimeSpan(20, 0, 0), "Evening");
        return slots;
    }

    private static string ComputeEndTime(string startTime, int durationMinutes)
    {
        if (TimeSpan.TryParse(startTime, out var ts))
        {
            return ts.Add(TimeSpan.FromMinutes(durationMinutes)).ToString(@"hh\:mm");
        }
        return startTime;
    }
}
