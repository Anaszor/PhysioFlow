using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Application.Features.Appointments;
using PhysioFlow.Application.Features.AuditLogs;
using PhysioFlow.Application.Features.Clients;
using PhysioFlow.Application.Features.Consultations;
using PhysioFlow.Application.Features.Dashboard;
using PhysioFlow.Application.Features.Intake;
using PhysioFlow.Application.Features.Profile;
using PhysioFlow.Application.Features.Therapists;
using PhysioFlow.Application.Features.TreatmentPlans;
using PhysioFlow.Application.Features.Users;
using PhysioFlow.Application.Features.WhatsApp;
using PhysioFlow.Infrastructure.Common;
using PhysioFlow.Infrastructure.ExternalServices;
using PhysioFlow.Infrastructure.Identity;
using PhysioFlow.Infrastructure.Messaging;
using PhysioFlow.Infrastructure.Persistence;
using PhysioFlow.Infrastructure.Persistence.Interceptors;
using PhysioFlow.Infrastructure.Services;
using PhysioFlow.Infrastructure.Storage;

namespace PhysioFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUserService>();
        services.AddScoped<AuditableEntityInterceptor>();

        // Database (PostgreSQL or SQLite preserving existing repo-root physioclinic.db)
        var provider = configuration.GetValue<string>("DatabaseProvider") ?? "Sqlite";
        var pgConn = configuration.GetConnectionString("PostgreSqlConnection");
        var sqliteConn = ResolveSqliteConnectionString(configuration.GetConnectionString("SqliteConnection"), environment.ContentRootPath);

        services.AddDbContext<PhysioDbContext>((sp, options) =>
        {
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>());

            if (provider.Equals("PostgreSql", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pgConn))
            {
                options.UseNpgsql(pgConn);
            }
            else
            {
                options.UseSqlite(sqliteConn);
            }
        });

        // Persist Data Protection keys in shared DB for stateless multi-instance deployments
        services.AddDataProtection()
            .SetApplicationName("PhysioFlow")
            .PersistKeysToDbContext<PhysioDbContext>();

        // ASP.NET Core Identity with strong password policy & brute-force lockout
        services.AddIdentity<ApplicationUser, IdentityRole>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireNonAlphanumeric = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;

            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

            options.User.RequireUniqueEmail = true;
            options.SignIn.RequireConfirmedAccount = false;
        })
        .AddEntityFrameworkStores<PhysioDbContext>()
        .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>()
        .AddDefaultTokenProviders();

        // Validate security stamp promptly so revoked sessions/role changes take effect immediately
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.FromSeconds(15);
        });

        // Hardened Cookie Settings
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.Name = ".PhysioFlow.Session";
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.LoginPath = "/Account/Login";
            options.LogoutPath = "/Account/Logout";
            options.AccessDeniedPath = "/Account/AccessDenied";
            options.SlidingExpiration = true;
        });

        // Deny-by-default global FallbackPolicy + Permission-based RBAC
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        });

        // Health Checks (/health/live vs /health/ready)
        services.AddHealthChecks()
            .AddDbContextCheck<PhysioDbContext>("database", tags: ["ready"]);

        // External services & Transactional Outbox worker
        services.Configure<WhatsAppSettings>(configuration.GetSection("WhatsApp"));
        services.AddHttpClient<IWhatsAppService, WhatsAppService>();
        services.AddHostedService<OutboxProcessorBackgroundService>();

        // Core Infrastructure & Feature Services
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<IFileStorage, LocalObjectFileStorage>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IClientService, ClientService>();
        services.AddScoped<IAppointmentService, AppointmentService>();
        services.AddScoped<IIntakeService, IntakeService>();
        services.AddScoped<IConsultationService, ConsultationService>();
        services.AddScoped<ITreatmentPlanService, TreatmentPlanService>();
        services.AddScoped<ITherapistService, TherapistService>();
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IWhatsAppManagementService, WhatsAppManagementService>();

        return services;
    }

    private static string ResolveSqliteConnectionString(string? configured, string contentRootPath)
    {
        if (!string.IsNullOrWhiteSpace(configured) && !configured.Equals("Data Source=physioclinic.db", StringComparison.OrdinalIgnoreCase))
        {
            return configured;
        }

        // Preserve existing repository-root physioclinic.db seamlessly when running from src/Presentation/PhysioFlow.Web
        var dir = new DirectoryInfo(contentRootPath);
        for (var i = 0; i < 4 && dir is not null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "physioclinic.db");
            if (File.Exists(candidate))
            {
                return $"Data Source={candidate}";
            }
            dir = dir.Parent;
        }

        return configured ?? "Data Source=physioclinic.db";
    }
}
