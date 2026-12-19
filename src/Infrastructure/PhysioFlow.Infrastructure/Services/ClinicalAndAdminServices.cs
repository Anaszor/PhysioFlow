using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Common.Models;
using PhysioFlow.Application.Features.Appointments;
using PhysioFlow.Application.Features.AuditLogs;
using PhysioFlow.Application.Features.Consultations;
using PhysioFlow.Application.Features.Intake;
using PhysioFlow.Application.Features.Therapists;
using PhysioFlow.Application.Features.TreatmentPlans;
using PhysioFlow.Application.Features.Users;
using PhysioFlow.Application.Features.WhatsApp;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Domain.Exceptions;
using PhysioFlow.Infrastructure.ExternalServices;
using PhysioFlow.Infrastructure.Identity;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.Services;

public sealed class IntakeService : IIntakeService
{
    private readonly PhysioDbContext _db;
    private readonly IDateTimeProvider _dateTime;
    private readonly IAuditLogger _auditLogger;

    public IntakeService(PhysioDbContext db, IDateTimeProvider dateTime, IAuditLogger auditLogger)
    {
        _db = db;
        _dateTime = dateTime;
        _auditLogger = auditLogger;
    }

    public async Task<CreateIntakeRequest> GetNewIntakePageAsync(int? clientId, CancellationToken cancellationToken = default)
    {
        var today = _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue);
        var vm = new CreateIntakeRequest
        {
            DateOfBirth = today.AddYears(-30),
            OnsetDate = today,
            PainLevel = 5,
            IsNewClient = true
        };

        if (clientId.HasValue)
        {
            var existing = await _db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId.Value, cancellationToken);
            if (existing is not null)
            {
                vm.IsNewClient = false;
                vm.ExistingClientId = existing.Id;
                vm.FullName = existing.FullName;
                vm.Phone = existing.Phone;
            }
        }

        vm.ClientsList = await _db.Clients
            .AsNoTracking()
            .OrderBy(c => c.FullName)
            .Take(PagedResult<ClientOptionDto>.MaxPageSize)
            .Select(c => new ClientOptionDto(c.Id, c.FullName, c.Phone))
            .ToListAsync(cancellationToken);

        return vm;
    }

    public async Task<Result<int>> CreateIntakeAsync(CreateIntakeRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.BodyPart))
        {
            return Result<int>.Failure("Please select the anatomical pain location.");
        }

        if (request.IsNewClient && (string.IsNullOrWhiteSpace(request.FullName) || string.IsNullOrWhiteSpace(request.Phone)))
        {
            return Result<int>.Failure("Full name and phone are required for a new patient.");
        }

        if (!request.IsNewClient && !request.ExistingClientId.HasValue)
        {
            return Result<int>.Failure("Please select an existing patient.");
        }

        // Single atomic transaction so a failed intake never leaves an orphaned Client row.
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

        int resolvedClientId;
        if (request.IsNewClient)
        {
            var client = new Client
            {
                FullName = request.FullName.Trim(),
                Phone = request.Phone.Trim(),
                Gender = request.Gender,
                DateOfBirth = request.DateOfBirth == default
                    ? _dateTime.TodayUtc.AddYears(-30).ToDateTime(TimeOnly.MinValue)
                    : request.DateOfBirth,
                Occupation = request.Occupation?.Trim()
            };
            _db.Clients.Add(client);
            await _db.SaveChangesAsync(cancellationToken);
            resolvedClientId = client.Id;
        }
        else
        {
            resolvedClientId = request.ExistingClientId!.Value;
        }

        var intake = new IntakeForm
        {
            ClientId = resolvedClientId,
            BodyPart = request.BodyPart.Trim(),
            InjuryType = string.IsNullOrWhiteSpace(request.InjuryType) ? request.BodyPart.Trim() : request.InjuryType.Trim(),
            InjuryCause = request.InjuryCause?.Trim(),
            OnsetDate = request.OnsetDate == default
                ? _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue)
                : request.OnsetDate,
            PainLevel = Math.Clamp(request.PainLevel, 1, 10),
            PainDescription = request.PainDescription?.Trim(),
            Symptoms = request.Symptoms?.Trim(),
            MedicalHistoryFlags = request.MedicalHistoryFlags?.Trim(),
            HasRadiologyReports = request.HasRadiologyReports
        };

        _db.IntakeForms.Add(intake);
        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Intake.Created",
            nameof(IntakeForm),
            intake.Id.ToString(),
            newValues: new { ClientId = resolvedClientId, intake.BodyPart, intake.PainLevel },
            cancellationToken: cancellationToken);

        return Result<int>.Success(resolvedClientId);
    }
}

public sealed class ConsultationService : IConsultationService
{
    private readonly PhysioDbContext _db;
    private readonly IDateTimeProvider _dateTime;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _auditLogger;

    public ConsultationService(
        PhysioDbContext db,
        IDateTimeProvider dateTime,
        ICurrentUser currentUser,
        IAuditLogger auditLogger)
    {
        _db = db;
        _dateTime = dateTime;
        _currentUser = currentUser;
        _auditLogger = auditLogger;
    }

    public async Task<CreateConsultationRequest> GetCreatePageAsync(int? clientId, CancellationToken cancellationToken = default)
    {
        var dto = new CreateConsultationRequest
        {
            ConsultationDate = _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue),
            TherapistId = _currentUser.TherapistId ?? 0
        };

        if (clientId.HasValue)
        {
            var client = await _db.Clients
                .AsNoTracking()
                .Include(c => c.IntakeForms.OrderByDescending(i => i.CreatedAtUtc).Take(1))
                .FirstOrDefaultAsync(c => c.Id == clientId.Value, cancellationToken);

            if (client is not null)
            {
                dto.ClientId = client.Id;
                dto.ClientName = client.FullName;
                dto.ClientPhone = client.Phone;
                dto.ClientAge = client.CalculateAge(_dateTime.TodayUtc);
                dto.ClientOccupation = client.Occupation;

                var latest = client.IntakeForms.FirstOrDefault();
                if (latest is not null)
                {
                    dto.ChiefComplaint = $"{latest.BodyPart} — {latest.InjuryType} (VAS {latest.PainLevel}/10)";
                }
            }
        }

        dto.Clients = await _db.Clients
            .AsNoTracking()
            .OrderBy(c => c.FullName)
            .Take(PagedResult<ClientOptionDto>.MaxPageSize)
            .Select(c => new ClientOptionDto(c.Id, c.FullName, c.Phone))
            .ToListAsync(cancellationToken);

        dto.Therapists = await _db.Therapists
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new TherapistOptionDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        if (dto.TherapistId == 0 && dto.Therapists.Count > 0)
        {
            dto.TherapistId = dto.Therapists[0].Id;
        }

        return dto;
    }

    public async Task<Result<int>> CreateConsultationAsync(CreateConsultationRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ClientId <= 0 || request.TherapistId <= 0)
        {
            return Result<int>.Failure("Client and therapist are required.");
        }

        if (_currentUser.IsInRole(ClinicRoles.Doctor)
            && !_currentUser.HasPermission(Permissions.Appointments.ManageAll)
            && _currentUser.TherapistId.HasValue
            && request.TherapistId != _currentUser.TherapistId.Value)
        {
            throw new ForbiddenAccessException("Doctors can only record consultations under their own therapist profile.");
        }

        var entity = new Consultation
        {
            ClientId = request.ClientId,
            TherapistId = request.TherapistId,
            ConsultationDate = request.ConsultationDate == default
                ? _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue)
                : request.ConsultationDate,
            ChiefComplaint = request.ChiefComplaint.Trim(),
            RangeOfMotionFindings = request.RangeOfMotionFindings?.Trim(),
            MuscleStrengthTests = request.MuscleStrengthTests?.Trim(),
            Diagnosis = request.Diagnosis.Trim(),
            TreatmentGoals = request.TreatmentGoals?.Trim(),
            ClinicalNotes = request.ClinicalNotes?.Trim()
        };

        _db.Consultations.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Consultation.Created",
            nameof(Consultation),
            entity.Id.ToString(),
            newValues: new { entity.ClientId, entity.TherapistId, entity.Diagnosis },
            cancellationToken: cancellationToken);

        return Result<int>.Success(entity.ClientId);
    }
}

public sealed class TreatmentPlanService : ITreatmentPlanService
{
    private readonly PhysioDbContext _db;
    private readonly IDateTimeProvider _dateTime;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _auditLogger;

    public TreatmentPlanService(
        PhysioDbContext db,
        IDateTimeProvider dateTime,
        ICurrentUser currentUser,
        IAuditLogger auditLogger)
    {
        _db = db;
        _dateTime = dateTime;
        _currentUser = currentUser;
        _auditLogger = auditLogger;
    }

    public async Task<PagedResult<TreatmentPlanListItemDto>> GetPlansAsync(
        string? status,
        int page = 1,
        int pageSize = 24,
        CancellationToken cancellationToken = default)
    {
        var (safePage, safeSize) = PagedResult<TreatmentPlanListItemDto>.Normalize(page, pageSize);

        var query = _db.TreatmentPlans.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(tp => tp.Status == status);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(tp => tp.CreatedAtUtc)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(tp => new TreatmentPlanListItemDto(
                tp.Id,
                tp.ClientId,
                tp.Client != null ? tp.Client.FullName : string.Empty,
                tp.TherapistId,
                tp.Therapist != null ? tp.Therapist.FullName : string.Empty,
                tp.Therapist != null ? tp.Therapist.ColorTag : "#0f766e",
                tp.Title,
                tp.Status,
                tp.CompletedSessions,
                tp.TotalSessions,
                tp.TotalSessions > 0 ? (int)Math.Round((double)tp.CompletedSessions / tp.TotalSessions * 100) : 0,
                tp.Frequency,
                tp.Modalities,
                tp.StartDate))
            .ToListAsync(cancellationToken);

        return new PagedResult<TreatmentPlanListItemDto>
        {
            Items = items,
            Page = safePage,
            PageSize = safeSize,
            TotalCount = total
        };
    }

    public async Task<CreateTreatmentPlanRequest> GetCreatePageAsync(
        int? clientId,
        int? consultationId,
        CancellationToken cancellationToken = default)
    {
        var today = _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue);
        var req = new CreateTreatmentPlanRequest
        {
            ClientId = clientId ?? 0,
            ConsultationId = consultationId,
            TherapistId = _currentUser.TherapistId ?? 0,
            StartDate = today,
            ExpectedEndDate = today.AddDays(30),
            TotalSessions = 10,
            Frequency = "3 sessions / week"
        };

        if (consultationId.HasValue)
        {
            var con = await _db.Consultations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == consultationId.Value, cancellationToken);
            if (con is not null)
            {
                req.TherapistId = con.TherapistId;
                req.ClientId = con.ClientId;
                req.Title = con.Diagnosis;
            }
        }

        req.Clients = await _db.Clients
            .AsNoTracking()
            .OrderBy(c => c.FullName)
            .Take(PagedResult<ClientOptionDto>.MaxPageSize)
            .Select(c => new ClientOptionDto(c.Id, c.FullName, c.Phone))
            .ToListAsync(cancellationToken);

        req.Therapists = await _db.Therapists
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new TherapistOptionDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        return req;
    }

    public async Task<Result<int>> CreatePlanAsync(CreateTreatmentPlanRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ClientId <= 0 || request.TherapistId <= 0)
        {
            return Result<int>.Failure("Client and therapist are required.");
        }

        var entity = new TreatmentPlan
        {
            ClientId = request.ClientId,
            TherapistId = request.TherapistId,
            ConsultationId = request.ConsultationId,
            Title = request.Title.Trim(),
            TotalSessions = Math.Clamp(request.TotalSessions, 1, 100),
            CompletedSessions = 0,
            Frequency = request.Frequency.Trim(),
            Modalities = request.Modalities.Trim(),
            MedicationAndHomeCare = request.MedicationAndHomeCare?.Trim(),
            HomeExercises = request.HomeExercises?.Trim(),
            Status = "Active",
            StartDate = request.StartDate == default
                ? _dateTime.TodayUtc.ToDateTime(TimeOnly.MinValue)
                : request.StartDate,
            ExpectedEndDate = request.ExpectedEndDate
        };

        _db.TreatmentPlans.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "TreatmentPlan.Created",
            nameof(TreatmentPlan),
            entity.Id.ToString(),
            newValues: new { entity.ClientId, entity.Title, entity.TotalSessions },
            cancellationToken: cancellationToken);

        return Result<int>.Success(entity.Id);
    }

    public async Task<TreatmentPlanDetailDto?> GetPlanDetailsAsync(int id, CancellationToken cancellationToken = default)
    {
        var plan = await _db.TreatmentPlans
            .AsNoTracking()
            .Include(tp => tp.Client)
            .Include(tp => tp.Therapist)
            .Include(tp => tp.Consultation)
            .Include(tp => tp.Appointments.OrderByDescending(a => a.AppointmentDate))
            .FirstOrDefaultAsync(tp => tp.Id == id, cancellationToken);

        if (plan is null)
        {
            return null;
        }

        return new TreatmentPlanDetailDto(
            plan.Id,
            plan.ClientId,
            plan.Client?.FullName ?? string.Empty,
            plan.Client?.Phone,
            plan.TherapistId,
            plan.Therapist?.FullName ?? string.Empty,
            plan.Therapist?.Title ?? string.Empty,
            plan.Therapist?.ColorTag ?? "#0f766e",
            plan.Title,
            plan.Status,
            plan.CompletedSessions,
            plan.TotalSessions,
            plan.ProgressPercentage,
            plan.Frequency,
            plan.Modalities,
            plan.MedicationAndHomeCare,
            plan.HomeExercises,
            plan.Consultation?.Diagnosis,
            plan.StartDate,
            plan.ExpectedEndDate,
            plan.ConcurrencyStamp,
            plan.Appointments.Select(a => new TreatmentPlanAppointmentDto(
                a.Id, a.AppointmentDate, a.StartTime, a.EndTime, a.SessionNumber, a.Status, a.PainLevelAfter, a.ClinicalNotes)).ToList());
    }

    public async Task<Result<int>> IncrementSessionAsync(int id, string? concurrencyStamp, CancellationToken cancellationToken = default)
    {
        var plan = await _db.TreatmentPlans.FirstOrDefaultAsync(tp => tp.Id == id, cancellationToken);
        if (plan is null)
        {
            throw new NotFoundException(nameof(TreatmentPlan), id);
        }

        if (_currentUser.IsInRole(ClinicRoles.Doctor)
            && !_currentUser.HasPermission(Permissions.Appointments.ManageAll)
            && _currentUser.TherapistId.HasValue
            && plan.TherapistId != _currentUser.TherapistId.Value)
        {
            throw new ForbiddenAccessException();
        }

        if (!string.IsNullOrWhiteSpace(concurrencyStamp)
            && !string.Equals(plan.ConcurrencyStamp, concurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        if (plan.CompletedSessions < plan.TotalSessions)
        {
            plan.CompletedSessions++;
            if (plan.CompletedSessions >= plan.TotalSessions)
            {
                plan.Status = "Completed";
            }
            await _db.SaveChangesAsync(cancellationToken);

            await _auditLogger.LogAsync(
                "TreatmentPlan.SessionIncremented",
                nameof(TreatmentPlan),
                plan.Id.ToString(),
                newValues: new { plan.CompletedSessions, plan.TotalSessions, plan.Status },
                cancellationToken: cancellationToken);
        }

        return Result<int>.Success(plan.CompletedSessions);
    }
}

public sealed class TherapistService : ITherapistService
{
    private readonly PhysioDbContext _db;
    private readonly IAuditLogger _auditLogger;

    public TherapistService(PhysioDbContext db, IAuditLogger auditLogger)
    {
        _db = db;
        _auditLogger = auditLogger;
    }

    public async Task<IReadOnlyList<TherapistListItemDto>> GetTherapistsAsync(CancellationToken cancellationToken = default)
    {
        return await _db.Therapists
            .AsNoTracking()
            .OrderByDescending(t => t.IsActive)
            .ThenBy(t => t.FullName)
            .Select(t => new TherapistListItemDto(
                t.Id,
                t.FullName,
                t.Title,
                t.Specialization,
                t.Phone,
                t.Email,
                t.ColorTag,
                t.IsActive,
                t.Appointments.Count(),
                t.Consultations.Count(),
                t.TreatmentPlans.Count()))
            .ToListAsync(cancellationToken);
    }

    public async Task<UpsertTherapistRequest?> GetTherapistForEditAsync(int id, CancellationToken cancellationToken = default)
    {
        return await _db.Therapists
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new UpsertTherapistRequest
            {
                Id = t.Id,
                FullName = t.FullName,
                Title = t.Title,
                Specialization = t.Specialization,
                Phone = t.Phone,
                Email = t.Email,
                ColorTag = t.ColorTag,
                IsActive = t.IsActive,
                ConcurrencyStamp = t.ConcurrencyStamp
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Result<int>> CreateTherapistAsync(UpsertTherapistRequest request, CancellationToken cancellationToken = default)
    {
        var entity = new Therapist
        {
            FullName = request.FullName.Trim(),
            Title = request.Title.Trim(),
            Specialization = request.Specialization.Trim(),
            Phone = request.Phone.Trim(),
            Email = request.Email.Trim(),
            ColorTag = string.IsNullOrWhiteSpace(request.ColorTag) ? "#0f766e" : request.ColorTag.Trim(),
            IsActive = request.IsActive
        };

        _db.Therapists.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Therapist.Created",
            nameof(Therapist),
            entity.Id.ToString(),
            newValues: new { entity.FullName, entity.Email },
            cancellationToken: cancellationToken);

        return Result<int>.Success(entity.Id);
    }

    public async Task<Result> UpdateTherapistAsync(UpsertTherapistRequest request, CancellationToken cancellationToken = default)
    {
        var entity = await _db.Therapists.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (entity is null)
        {
            throw new NotFoundException(nameof(Therapist), request.Id);
        }

        if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp)
            && !string.Equals(entity.ConcurrencyStamp, request.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        entity.FullName = request.FullName.Trim();
        entity.Title = request.Title.Trim();
        entity.Specialization = request.Specialization.Trim();
        entity.Phone = request.Phone.Trim();
        entity.Email = request.Email.Trim();
        entity.ColorTag = string.IsNullOrWhiteSpace(request.ColorTag) ? "#0f766e" : request.ColorTag.Trim();
        entity.IsActive = request.IsActive;

        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Therapist.Updated",
            nameof(Therapist),
            entity.Id.ToString(),
            newValues: new { entity.FullName, entity.IsActive },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result<bool>> ToggleStatusAsync(int id, CancellationToken cancellationToken = default)
    {
        var entity = await _db.Therapists.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (entity is null)
        {
            throw new NotFoundException(nameof(Therapist), id);
        }

        entity.IsActive = !entity.IsActive;
        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Therapist.StatusToggled",
            nameof(Therapist),
            id.ToString(),
            newValues: new { entity.IsActive },
            cancellationToken: cancellationToken);

        return Result<bool>.Success(entity.IsActive);
    }

    public async Task<Result<(bool WasSoftDeleted, string FullName)>> RemoveOrDeactivateAsync(int id, CancellationToken cancellationToken = default)
    {
        var entity = await _db.Therapists.FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (entity is null)
        {
            return Result<(bool, string)>.Failure("Therapist not found.", "not_found");
        }

        var hasRecords = await _db.Appointments.AnyAsync(a => a.TherapistId == id, cancellationToken)
                      || await _db.Consultations.AnyAsync(c => c.TherapistId == id, cancellationToken)
                      || await _db.TreatmentPlans.AnyAsync(tp => tp.TherapistId == id, cancellationToken);

        var name = entity.FullName;
        if (hasRecords)
        {
            entity.IsActive = false;
            await _db.SaveChangesAsync(cancellationToken);
            await _auditLogger.LogAsync("Therapist.Deactivated", nameof(Therapist), id.ToString(), cancellationToken: cancellationToken);
            return Result<(bool, string)>.Success((false, name));
        }

        _db.Therapists.Remove(entity); // Soft delete via interceptor
        await _db.SaveChangesAsync(cancellationToken);
        await _auditLogger.LogAsync("Therapist.SoftDeleted", nameof(Therapist), id.ToString(), cancellationToken: cancellationToken);
        return Result<(bool, string)>.Success((true, name));
    }
}

public sealed class UserManagementService : IUserManagementService
{
    private readonly PhysioDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTime;
    private readonly IAuditLogger _auditLogger;

    public UserManagementService(
        PhysioDbContext db,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ICurrentUser currentUser,
        IDateTimeProvider dateTime,
        IAuditLogger auditLogger)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
        _currentUser = currentUser;
        _dateTime = dateTime;
        _auditLogger = auditLogger;
    }

    /// <summary>
    /// Eliminates the legacy N+1 GetRolesAsync loop using a single projection query across Users, UserRoles, Roles, and Therapists.
    /// </summary>
    public async Task<PagedResult<StaffUserDto>> GetStaffUsersAsync(int page = 1, int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var (safePage, safeSize) = PagedResult<StaffUserDto>.Normalize(page, pageSize);

        var total = await _db.Users.AsNoTracking().CountAsync(cancellationToken);

        var joined = await (
            from u in _db.Users.AsNoTracking()
            join ur in _db.UserRoles.AsNoTracking() on u.Id equals ur.UserId into urGroup
            from ur in urGroup.DefaultIfEmpty()
            join r in _db.Roles.AsNoTracking() on ur.RoleId equals r.Id into rGroup
            from r in rGroup.DefaultIfEmpty()
            join th in _db.Therapists.AsNoTracking() on u.TherapistId equals th.Id into thGroup
            from th in thGroup.DefaultIfEmpty()
            orderby u.CreatedAt
            select new
            {
                u.Id,
                u.FullName,
                Email = u.Email ?? string.Empty,
                Role = r != null ? r.Name : string.Empty,
                u.RoleTitle,
                u.TherapistId,
                LinkedTherapist = th != null ? th.FullName : null,
                u.IsActive,
                u.TwoFactorEnabled,
                u.CreatedAt
            })
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .ToListAsync(cancellationToken);

        var items = joined
            .GroupBy(x => x.Id)
            .Select(g =>
            {
                var first = g.First();
                return new StaffUserDto(
                    first.Id,
                    first.FullName,
                    first.Email,
                    first.Role ?? string.Empty,
                    first.RoleTitle,
                    first.TherapistId,
                    first.LinkedTherapist,
                    first.IsActive,
                    first.TwoFactorEnabled,
                    new DateTimeOffset(DateTime.SpecifyKind(first.CreatedAt, DateTimeKind.Utc)));
            })
            .ToList();

        return new PagedResult<StaffUserDto>
        {
            Items = items,
            Page = safePage,
            PageSize = safeSize,
            TotalCount = total
        };
    }

    public async Task<CreateStaffRequest> GetCreateStaffPageAsync(CancellationToken cancellationToken = default)
    {
        var therapists = await _db.Therapists
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.FullName)
            .Select(t => new TherapistOptionDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        return new CreateStaffRequest { Therapists = therapists };
    }

    public async Task<Result<string>> CreateStaffAsync(CreateStaffRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await _userManager.FindByEmailAsync(request.Email.Trim());
        if (existing is not null)
        {
            return Result<string>.Failure("Email address is already registered.", "email_taken");
        }

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            FullName = request.FullName.Trim(),
            RoleTitle = request.RoleTitle?.Trim(),
            TherapistId = request.Role == ClinicRoles.Doctor ? request.TherapistId : null,
            PreferredLanguage = "ar",
            TimeZoneId = "Asia/Amman",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = _dateTime.UtcNow.UtcDateTime
        };

        var createRes = await _userManager.CreateAsync(user, request.Password);
        if (!createRes.Succeeded)
        {
            return Result<string>.Failure(
                string.Join("; ", createRes.Errors.Select(e => e.Description)),
                "identity_error",
                createRes.Errors.Select(e => e.Description).ToList());
        }

        if (!await _roleManager.RoleExistsAsync(request.Role))
        {
            await _roleManager.CreateAsync(new IdentityRole(request.Role));
        }

        await _userManager.AddToRoleAsync(user, request.Role);

        await _auditLogger.LogAsync(
            "User.Created",
            nameof(ApplicationUser),
            user.Id,
            newValues: new { user.Email, user.FullName, request.Role },
            cancellationToken: cancellationToken);

        return Result<string>.Success(user.Id);
    }

    public async Task<EditStaffRequest?> GetEditStaffPageAsync(string id, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return null;
        }

        var roles = await _userManager.GetRolesAsync(user);
        var therapists = await _db.Therapists
            .AsNoTracking()
            .OrderBy(t => t.FullName)
            .Select(t => new TherapistOptionDto(t.Id, t.FullName, t.Title, t.Specialization, t.ColorTag))
            .ToListAsync(cancellationToken);

        return new EditStaffRequest
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            Role = roles.FirstOrDefault() ?? ClinicRoles.Receptionist,
            RoleTitle = user.RoleTitle,
            TherapistId = user.TherapistId,
            IsActive = user.IsActive,
            ConcurrencyStamp = user.ConcurrencyStamp ?? string.Empty,
            Therapists = therapists
        };
    }

    public async Task<Result> UpdateStaffAsync(EditStaffRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(request.Id);
        if (user is null)
        {
            throw new NotFoundException(nameof(ApplicationUser), request.Id);
        }

        if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp)
            && !string.Equals(user.ConcurrencyStamp, request.ConcurrencyStamp, StringComparison.Ordinal))
        {
            throw new ConcurrencyConflictException();
        }

        var trimmedEmail = request.Email.Trim();
        if (!string.Equals(user.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase))
        {
            var existing = await _userManager.FindByEmailAsync(trimmedEmail);
            if (existing is not null && existing.Id != user.Id)
            {
                return Result.Failure("Email address is already registered.", "email_taken");
            }
            user.Email = trimmedEmail;
            user.UserName = trimmedEmail;
        }

        var oldState = new { user.FullName, user.Email, user.RoleTitle, user.IsActive, user.TherapistId };

        user.FullName = request.FullName.Trim();
        user.RoleTitle = request.RoleTitle?.Trim();
        user.TherapistId = request.Role == ClinicRoles.Doctor ? request.TherapistId : null;
        user.IsActive = request.IsActive;

        var updateRes = await _userManager.UpdateAsync(user);
        if (!updateRes.Succeeded)
        {
            return Result.Failure(
                string.Join("; ", updateRes.Errors.Select(e => e.Description)),
                "identity_error",
                updateRes.Errors.Select(e => e.Description).ToList());
        }

        var rotateStamp = !request.IsActive || oldState.IsActive != request.IsActive;

        var currentRoles = await _userManager.GetRolesAsync(user);
        if (!currentRoles.Contains(request.Role))
        {
            await _userManager.RemoveFromRolesAsync(user, currentRoles);
            if (!await _roleManager.RoleExistsAsync(request.Role))
            {
                await _roleManager.CreateAsync(new IdentityRole(request.Role));
            }
            await _userManager.AddToRoleAsync(user, request.Role);
            rotateStamp = true;
        }

        if (!string.IsNullOrWhiteSpace(request.NewPassword))
        {
            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var passRes = await _userManager.ResetPasswordAsync(user, resetToken, request.NewPassword);
            if (!passRes.Succeeded)
            {
                return Result.Failure(
                    string.Join("; ", passRes.Errors.Select(e => e.Description)),
                    "password_reset_failed",
                    passRes.Errors.Select(e => e.Description).ToList());
            }
            rotateStamp = true;
        }

        // Immediately invalidate stale cookies whenever role, password, or active flag changes.
        if (rotateStamp)
        {
            await _userManager.UpdateSecurityStampAsync(user);
        }

        await _auditLogger.LogAsync(
            "User.Updated",
            nameof(ApplicationUser),
            user.Id,
            oldState,
            new { user.FullName, user.Email, request.Role, user.IsActive, SecurityStampRotated = rotateStamp },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> SoftDeleteStaffAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.Equals(_currentUser.UserId, id, StringComparison.Ordinal))
        {
            return Result.Failure("You cannot deactivate or delete your own active account.", "cannot_delete_self");
        }

        var user = await _userManager.FindByIdAsync(id);
        if (user is null)
        {
            return Result.Failure("User not found.", "not_found");
        }

        user.IsActive = false;
        user.IsDeleted = true;
        user.DeletedAtUtc = _dateTime.UtcNow;
        user.DeletedBy = _currentUser.UserId;
        await _userManager.UpdateAsync(user);
        await _userManager.UpdateSecurityStampAsync(user);

        await _auditLogger.LogAsync(
            "User.SoftDeleted",
            nameof(ApplicationUser),
            id,
            oldValues: new { user.Email, user.FullName },
            cancellationToken: cancellationToken);

        return Result.Success();
    }
}

public sealed class AuditLogService : IAuditLogService
{
    private readonly PhysioDbContext _db;

    public AuditLogService(PhysioDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<AuditLogItemDto>> GetAuditLogsAsync(
        string? action,
        string? entityType,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var (safePage, safeSize) = PagedResult<AuditLogItemDto>.Normalize(page, pageSize);

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(action))
        {
            var term = action.Trim();
            query = query.Where(l => l.Action.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            var term = entityType.Trim();
            query = query.Where(l => l.EntityType.Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(l => l.OccurredAtUtc)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(l => new AuditLogItemDto(
                l.Id,
                l.UserEmail,
                l.Action,
                l.EntityType,
                l.EntityId,
                l.OldValuesJson,
                l.NewValuesJson,
                l.IpAddress,
                l.CorrelationId,
                l.OccurredAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditLogItemDto>
        {
            Items = items,
            Page = safePage,
            PageSize = safeSize,
            TotalCount = total
        };
    }
}

public sealed class WhatsAppManagementService : IWhatsAppManagementService
{
    private readonly PhysioDbContext _db;
    private readonly IWhatsAppService _whatsApp;
    private readonly IDateTimeProvider _dateTime;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditLogger _auditLogger;

    public WhatsAppManagementService(
        PhysioDbContext db,
        IWhatsAppService whatsApp,
        IDateTimeProvider dateTime,
        ICurrentUser currentUser,
        IAuditLogger auditLogger)
    {
        _db = db;
        _whatsApp = whatsApp;
        _dateTime = dateTime;
        _currentUser = currentUser;
        _auditLogger = auditLogger;
    }

    public async Task<WhatsAppPageDto> GetPageAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _whatsApp.GetEffectiveSettingsAsync(cancellationToken);
        var status = await _whatsApp.GetSessionStatusAsync(cancellationToken);
        string? qrCode = status.Status == "qr_ready" ? await _whatsApp.GetQrCodeAsync(cancellationToken) : null;

        var pending = await _db.OutboxMessages.AsNoTracking().CountAsync(m => m.Status == OutboxStatus.Pending, cancellationToken);
        var processed = await _db.OutboxMessages.AsNoTracking().CountAsync(m => m.Status == OutboxStatus.Processed, cancellationToken);
        var deadLettered = await _db.OutboxMessages.AsNoTracking().CountAsync(m => m.Status == OutboxStatus.DeadLettered, cancellationToken);

        return new WhatsAppPageDto(settings, status, qrCode, new OutboxSummaryDto(pending, processed, deadLettered));
    }

    public async Task<Result> SaveSettingsAsync(SaveWhatsAppSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var nowUtc = _dateTime.UtcNow;
        var actor = _currentUser.UserId ?? "system";

        var pairs = new List<(string Key, string Value, bool IsSecret)>
        {
            ($"{WhatsAppService.Prefix}Enabled", "true", false),
            ($"{WhatsAppService.Prefix}Provider", request.Provider.Trim(), false),
            ($"{WhatsAppService.Prefix}InstanceId", request.InstanceId.Trim(), false),
            ($"{WhatsAppService.Prefix}ApiUrl", (request.ApiUrl ?? string.Empty).Trim(), false),
            ($"{WhatsAppService.Prefix}SenderNumber", request.SenderNumber.Trim(), false),
            ($"{WhatsAppService.Prefix}ClinicName", request.ClinicName.Trim(), false),
            ($"{WhatsAppService.Prefix}AutoSendOnBooking", request.AutoSendOnBooking.ToString(), false),
            ($"{WhatsAppService.Prefix}AutoSendOnCancel", request.AutoSendOnCancel.ToString(), false)
        };

        if (!string.IsNullOrWhiteSpace(request.ApiToken))
        {
            pairs.Add(($"{WhatsAppService.Prefix}ApiToken", request.ApiToken.Trim(), true));
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        var keys = pairs.Select(p => p.Key).ToList();
        var existing = await _db.ClinicSettings
            .Where(s => keys.Contains(s.Key))
            .ToDictionaryAsync(s => s.Key, StringComparer.OrdinalIgnoreCase, cancellationToken);

        foreach (var (key, value, isSecret) in pairs)
        {
            if (existing.TryGetValue(key, out var row))
            {
                row.Value = value;
                row.IsSecret = isSecret;
                row.UpdatedAtUtc = nowUtc;
                row.UpdatedBy = actor;
                row.ConcurrencyStamp = Guid.NewGuid().ToString("N");
            }
            else
            {
                _db.ClinicSettings.Add(new ClinicSetting
                {
                    Key = key,
                    Value = value,
                    IsSecret = isSecret,
                    UpdatedAtUtc = nowUtc,
                    UpdatedBy = actor,
                    ConcurrencyStamp = Guid.NewGuid().ToString("N")
                });
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "WhatsApp.SettingsSaved",
            nameof(ClinicSetting),
            "WhatsApp",
            newValues: new { request.Provider, request.SenderNumber, request.AutoSendOnBooking, request.AutoSendOnCancel, TokenUpdated = !string.IsNullOrWhiteSpace(request.ApiToken) },
            cancellationToken: cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RetryDeadLetteredAsync(CancellationToken cancellationToken = default)
    {
        var failed = await _db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.DeadLettered)
            .ToListAsync(cancellationToken);

        var nowUtc = _dateTime.UtcNow;
        foreach (var msg in failed)
        {
            msg.Status = OutboxStatus.Pending;
            msg.RetryCount = 0;
            msg.DeadLetteredAtUtc = null;
            msg.NextAttemptAtUtc = nowUtc;
        }

        await _db.SaveChangesAsync(cancellationToken);

        await _auditLogger.LogAsync(
            "Outbox.DeadLetterRequeued",
            nameof(OutboxMessage),
            failed.Count.ToString(),
            cancellationToken: cancellationToken);

        return Result.Success();
    }
}
