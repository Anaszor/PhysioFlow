using Microsoft.EntityFrameworkCore;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Clients;
using PhysioFlow.Application.Features.Dashboard;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Domain.Exceptions;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.Services;

public sealed class DashboardService : IDashboardService
{
    private readonly PhysioDbContext _db;
    private readonly IDateTimeProvider _dateTime;
    private readonly ICurrentUser _currentUser;

    public DashboardService(PhysioDbContext db, IDateTimeProvider dateTime, ICurrentUser currentUser)
    {
        _db = db;
        _dateTime = dateTime;
        _currentUser = currentUser;
    }

    public async Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var today = _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue);
        var weekAgo = today.AddDays(-7);

        var apptQuery = _db.Appointments
            .AsNoTracking()
            .Where(a => a.AppointmentDate == today);

        if (_currentUser.IsInRole(ClinicRoles.Doctor)
            && !_currentUser.HasPermission(Permissions.Appointments.ManageAll)
            && _currentUser.TherapistId.HasValue)
        {
            apptQuery = apptQuery.Where(a => a.TherapistId == _currentUser.TherapistId.Value);
        }

        var todayAppointments = await apptQuery
            .OrderBy(a => a.StartTime)
            .Select(a => new DashboardAppointmentDto(
                a.Id,
                a.ClientId,
                a.Client != null ? a.Client.FullName : string.Empty,
                a.Client != null ? a.Client.Phone : null,
                a.Therapist != null ? a.Therapist.FullName : string.Empty,
                a.Therapist != null ? a.Therapist.ColorTag : "#0f766e",
                a.AppointmentDate,
                a.StartTime,
                a.EndTime,
                a.SessionNumber,
                a.Status))
            .ToListAsync(cancellationToken);

        var activePlans = await _db.TreatmentPlans
            .AsNoTracking()
            .Where(tp => tp.Status == "Active")
            .OrderByDescending(tp => tp.CreatedAtUtc)
            .Take(5)
            .Select(tp => new DashboardPlanDto(
                tp.Id,
                tp.ClientId,
                tp.Title,
                tp.Client != null ? tp.Client.FullName : string.Empty,
                tp.CompletedSessions,
                tp.TotalSessions,
                tp.TotalSessions > 0 ? (int)Math.Round((double)tp.CompletedSessions / tp.TotalSessions * 100) : 0,
                tp.Frequency))
            .ToListAsync(cancellationToken);

        var therapists = await _db.Therapists
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new DashboardTherapistDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        var totalClients = await _db.Clients.AsNoTracking().CountAsync(cancellationToken);
        var activePlansCount = await _db.TreatmentPlans.AsNoTracking().CountAsync(tp => tp.Status == "Active", cancellationToken);
        var completedThisWeek = await _db.Appointments
            .AsNoTracking()
            .CountAsync(a => a.Status == AppointmentStatus.Completed && a.AppointmentDate >= weekAgo, cancellationToken);

        return new DashboardDto(
            totalClients,
            todayAppointments.Count,
            activePlansCount,
            completedThisWeek,
            todayAppointments,
            activePlans,
            therapists);
    }
}

public sealed class ClientService : IClientService
{
    private readonly PhysioDbContext _db;
    private readonly IDateTimeProvider _dateTime;
    private readonly IAuditLogger _auditLogger;

    public ClientService(PhysioDbContext db, IDateTimeProvider dateTime, IAuditLogger auditLogger)
    {
        _db = db;
        _dateTime = dateTime;
        _auditLogger = auditLogger;
    }

    public async Task<PagedResult<ClientListItemDto>> GetClientsAsync(
        string? search,
        int page = 1,
        int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        var (safePage, safeSize) = PagedResult<ClientListItemDto>.Normalize(page, pageSize);
        var today = _dateTime.TodayUtc;

        var query = _db.Clients.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c =>
                c.FullName.Contains(term) ||
                c.Phone.Contains(term) ||
                (c.NationalId != null && c.NationalId.Contains(term)));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(c => c.CreatedAtUtc)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(c => new
            {
                c.Id,
                c.FullName,
                c.Phone,
                c.DateOfBirth,
                c.Gender,
                c.Occupation,
                LatestIntake = c.IntakeForms
                    .OrderByDescending(i => i.CreatedAtUtc)
                    .Select(i => new { i.BodyPart, i.InjuryType })
                    .FirstOrDefault(),
                ActivePlansCount = c.TreatmentPlans.Count(p => p.Status == "Active"),
                AppointmentsCount = c.Appointments.Count()
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(r =>
        {
            var dob = DateOnly.FromDateTime(r.DateOfBirth);
            var age = today.Year - dob.Year - (today < dob.AddYears(today.Year - dob.Year) ? 1 : 0);
            return new ClientListItemDto(
                r.Id,
                r.FullName,
                r.Phone,
                Math.Max(0, age),
                r.Gender,
                r.Occupation,
                r.LatestIntake?.BodyPart,
                r.LatestIntake?.InjuryType,
                r.ActivePlansCount,
                r.AppointmentsCount);
        }).ToList();

        return new PagedResult<ClientListItemDto>
        {
            Items = items,
            Page = safePage,
            PageSize = safeSize,
            TotalCount = total
        };
    }

    public async Task<ClientDetailDto?> GetClientDetailsAsync(int id, CancellationToken cancellationToken = default)
    {
        var client = await _db.Clients
            .AsNoTracking()
            .Include(c => c.IntakeForms.OrderByDescending(i => i.CreatedAtUtc))
            .Include(c => c.Consultations.OrderByDescending(con => con.ConsultationDate))
                .ThenInclude(con => con.Therapist)
            .Include(c => c.TreatmentPlans.OrderByDescending(tp => tp.CreatedAtUtc))
                .ThenInclude(tp => tp.Therapist)
            .Include(c => c.Appointments.OrderByDescending(a => a.AppointmentDate).ThenByDescending(a => a.StartTime))
                .ThenInclude(a => a.Therapist)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (client is null)
        {
            return null;
        }

        return new ClientDetailDto(
            client.Id,
            client.FullName,
            client.Phone,
            client.Email,
            client.Gender,
            client.DateOfBirth,
            client.CalculateAge(_dateTime.TodayUtc),
            client.Occupation,
            client.NationalId,
            client.EmergencyContact,
            client.Notes,
            client.CreatedAtUtc,
            client.ConcurrencyStamp,
            client.IntakeForms.Select(i => new ClientIntakeSummaryDto(
                i.Id, i.BodyPart, i.InjuryType, i.InjuryCause, i.PainLevel,
                i.PainDescription, i.Symptoms, i.MedicalHistoryFlags,
                i.HasRadiologyReports, i.OnsetDate, i.CreatedAtUtc)).ToList(),
            client.Consultations.Select(con => new ClientConsultationSummaryDto(
                con.Id, con.ConsultationDate, con.Therapist?.FullName ?? string.Empty,
                con.ChiefComplaint, con.Diagnosis, con.RangeOfMotionFindings,
                con.MuscleStrengthTests, con.TreatmentGoals, con.ClinicalNotes)).ToList(),
            client.TreatmentPlans.Select(tp => new ClientPlanSummaryDto(
                tp.Id, tp.Title, tp.Therapist?.FullName ?? string.Empty, tp.Status,
                tp.CompletedSessions, tp.TotalSessions, tp.ProgressPercentage,
                tp.Frequency, tp.Modalities, tp.StartDate)).ToList(),
            client.Appointments.Select(a => new ClientAppointmentSummaryDto(
                a.Id, a.AppointmentDate, a.StartTime, a.EndTime,
                a.Therapist?.FullName ?? string.Empty, a.Therapist?.ColorTag ?? "#0f766e",
                a.Status, a.SessionNumber, a.PainLevelAfter, a.ClinicalNotes)).ToList());
    }

    public async Task<UpdateClientRequest?> GetClientForEditAsync(int id, CancellationToken cancellationToken = default)
    {
        return await _db.Clients
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new UpdateClientRequest
            {
                Id = c.Id,
                FullName = c.FullName,
                Phone = c.Phone,
                Email = c.Email,
                Gender = c.Gender,
                DateOfBirth = c.DateOfBirth,
                Occupation = c.Occupation,
                NationalId = c.NationalId,
                EmergencyContact = c.EmergencyContact,
                Notes = c.Notes,
                ConcurrencyStamp = c.ConcurrencyStamp
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Result<int>> CreateClientAsync(CreateClientRequest request, CancellationToken cancellationToken = default)
    {
        var entity = new Client
        {
            FullName = request.FullName.Trim(),
            Phone = request.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
            Gender = request.Gender,
            DateOfBirth = request.DateOfBirth == default
                ? _dateTime.TodayUtc.AddYears(-28).ToDateTime(TimeOnly.MinValue)
                : request.DateOfBirth,
            Occupation = request.Occupation?.Trim(),
            NationalId = request.NationalId?.Trim(),
            EmergencyContact = request.EmergencyContact?.Trim(),
            Notes = request.Notes?.Trim()
        };

        _db.Clients.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Client.Created",
            nameof(Client),
            entity.Id.ToString(),
            newValues: new { entity.FullName, entity.Phone },
            cancellationToken: cancellationToken);

        return Result<int>.Success(entity.Id);
    }

    public async Task<Result> UpdateClientAsync(UpdateClientRequest request, CancellationToken cancellationToken = default)
    {
        var entity = await _db.Clients.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (entity is null)
        {
            throw new NotFoundException(nameof(Client), request.Id);
        }

        if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp)
            && !string.Equals(entity.ConcurrencyStamp, request.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        var oldValues = new { entity.FullName, entity.Phone, entity.Email, entity.Occupation };

        entity.FullName = request.FullName.Trim();
        entity.Phone = request.Phone.Trim();
        entity.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        entity.Gender = request.Gender;
        entity.DateOfBirth = request.DateOfBirth;
        entity.Occupation = request.Occupation?.Trim();
        entity.NationalId = request.NationalId?.Trim();
        entity.EmergencyContact = request.EmergencyContact?.Trim();
        entity.Notes = request.Notes?.Trim();

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }

        await _auditLogger.LogAsync(
            "Client.Updated",
            nameof(Client),
            entity.Id.ToString(),
            oldValues,
            new { entity.FullName, entity.Phone, entity.Email, entity.Occupation },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> QuickUpdateClientAsync(QuickUpdateClientRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.FullName) || string.IsNullOrWhiteSpace(request.Phone))
        {
            return Result.Failure("Full name and phone are required.");
        }

        var entity = await _db.Clients.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (entity is null)
        {
            throw new NotFoundException(nameof(Client), request.Id);
        }

        entity.FullName = request.FullName.Trim();
        entity.Phone = request.Phone.Trim();
        if (request.Occupation is not null) entity.Occupation = request.Occupation.Trim();
        if (request.NationalId is not null) entity.NationalId = request.NationalId.Trim();
        if (request.Notes is not null) entity.Notes = request.Notes.Trim();

        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Client.QuickUpdated",
            nameof(Client),
            entity.Id.ToString(),
            newValues: new { entity.FullName, entity.Phone },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result<string>> SoftDeleteClientAsync(int id, CancellationToken cancellationToken = default)
    {
        var entity = await _db.Clients.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity is null)
        {
            return Result<string>.Failure("Client not found.", "not_found");
        }

        var name = entity.FullName;
        // AuditableEntityInterceptor converts Remove() on ISoftDelete into a soft delete automatically.
        _db.Clients.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Client.SoftDeleted",
            nameof(Client),
            id.ToString(),
            oldValues: new { FullName = name },
            cancellationToken: cancellationToken);

        return Result<string>.Success(name);
    }
}
