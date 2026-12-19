using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Domain.Enums;
using PhysioFlow.Infrastructure.Identity;

namespace PhysioFlow.Infrastructure.Persistence.Seeders;

public static class DbInitializer
{
    // Compile-time static additive SQLite DDL whitelist preserving existing physioclinic.db data safely.
    private static readonly (string Table, string Column, string AlterSql)[] AdditiveSqliteColumns =
    [
        ("AspNetUsers", "PreferredLanguage", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"PreferredLanguage\" TEXT NOT NULL DEFAULT 'ar';"),
        ("AspNetUsers", "TimeZoneId", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"TimeZoneId\" TEXT NOT NULL DEFAULT 'Asia/Amman';"),
        ("AspNetUsers", "AvatarFileId", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"AvatarFileId\" TEXT NULL;"),
        ("AspNetUsers", "EmailNotificationsEnabled", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"EmailNotificationsEnabled\" INTEGER NOT NULL DEFAULT 1;"),
        ("AspNetUsers", "IsActive", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"IsActive\" INTEGER NOT NULL DEFAULT 1;"),
        ("AspNetUsers", "IsDeleted", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("AspNetUsers", "DeletedAtUtc", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("AspNetUsers", "DeletedBy", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("AspNetUsers", "PendingEmail", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"PendingEmail\" TEXT NULL;"),
        ("AspNetUsers", "PendingEmailTokenHash", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"PendingEmailTokenHash\" TEXT NULL;"),
        ("AspNetUsers", "PendingEmailExpiresAtUtc", "ALTER TABLE \"AspNetUsers\" ADD COLUMN \"PendingEmailExpiresAtUtc\" TEXT NULL;"),

        ("Clients", "CreatedBy", "ALTER TABLE \"Clients\" ADD COLUMN \"CreatedBy\" TEXT NULL;"),
        ("Clients", "UpdatedAtUtc", "ALTER TABLE \"Clients\" ADD COLUMN \"UpdatedAtUtc\" TEXT NULL;"),
        ("Clients", "UpdatedBy", "ALTER TABLE \"Clients\" ADD COLUMN \"UpdatedBy\" TEXT NULL;"),
        ("Clients", "IsDeleted", "ALTER TABLE \"Clients\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("Clients", "DeletedAtUtc", "ALTER TABLE \"Clients\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("Clients", "DeletedBy", "ALTER TABLE \"Clients\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("Clients", "ConcurrencyStamp", "ALTER TABLE \"Clients\" ADD COLUMN \"ConcurrencyStamp\" TEXT NOT NULL DEFAULT '';"),

        ("Therapists", "CreatedAt", "ALTER TABLE \"Therapists\" ADD COLUMN \"CreatedAt\" TEXT NOT NULL DEFAULT '2026-01-01T00:00:00.0000000+00:00';"),
        ("Therapists", "CreatedBy", "ALTER TABLE \"Therapists\" ADD COLUMN \"CreatedBy\" TEXT NULL;"),
        ("Therapists", "UpdatedAtUtc", "ALTER TABLE \"Therapists\" ADD COLUMN \"UpdatedAtUtc\" TEXT NULL;"),
        ("Therapists", "UpdatedBy", "ALTER TABLE \"Therapists\" ADD COLUMN \"UpdatedBy\" TEXT NULL;"),
        ("Therapists", "IsDeleted", "ALTER TABLE \"Therapists\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("Therapists", "DeletedAtUtc", "ALTER TABLE \"Therapists\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("Therapists", "DeletedBy", "ALTER TABLE \"Therapists\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("Therapists", "ConcurrencyStamp", "ALTER TABLE \"Therapists\" ADD COLUMN \"ConcurrencyStamp\" TEXT NOT NULL DEFAULT '';"),

        ("IntakeForms", "CreatedBy", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"CreatedBy\" TEXT NULL;"),
        ("IntakeForms", "UpdatedAtUtc", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"UpdatedAtUtc\" TEXT NULL;"),
        ("IntakeForms", "UpdatedBy", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"UpdatedBy\" TEXT NULL;"),
        ("IntakeForms", "IsDeleted", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("IntakeForms", "DeletedAtUtc", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("IntakeForms", "DeletedBy", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("IntakeForms", "ConcurrencyStamp", "ALTER TABLE \"IntakeForms\" ADD COLUMN \"ConcurrencyStamp\" TEXT NOT NULL DEFAULT '';"),

        ("Consultations", "CreatedBy", "ALTER TABLE \"Consultations\" ADD COLUMN \"CreatedBy\" TEXT NULL;"),
        ("Consultations", "UpdatedAtUtc", "ALTER TABLE \"Consultations\" ADD COLUMN \"UpdatedAtUtc\" TEXT NULL;"),
        ("Consultations", "UpdatedBy", "ALTER TABLE \"Consultations\" ADD COLUMN \"UpdatedBy\" TEXT NULL;"),
        ("Consultations", "IsDeleted", "ALTER TABLE \"Consultations\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("Consultations", "DeletedAtUtc", "ALTER TABLE \"Consultations\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("Consultations", "DeletedBy", "ALTER TABLE \"Consultations\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("Consultations", "ConcurrencyStamp", "ALTER TABLE \"Consultations\" ADD COLUMN \"ConcurrencyStamp\" TEXT NOT NULL DEFAULT '';"),

        ("TreatmentPlans", "CreatedBy", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"CreatedBy\" TEXT NULL;"),
        ("TreatmentPlans", "UpdatedAtUtc", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"UpdatedAtUtc\" TEXT NULL;"),
        ("TreatmentPlans", "UpdatedBy", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"UpdatedBy\" TEXT NULL;"),
        ("TreatmentPlans", "IsDeleted", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("TreatmentPlans", "DeletedAtUtc", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("TreatmentPlans", "DeletedBy", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("TreatmentPlans", "ConcurrencyStamp", "ALTER TABLE \"TreatmentPlans\" ADD COLUMN \"ConcurrencyStamp\" TEXT NOT NULL DEFAULT '';"),

        ("Appointments", "PatientSignatureFileId", "ALTER TABLE \"Appointments\" ADD COLUMN \"PatientSignatureFileId\" TEXT NULL;"),
        ("Appointments", "CreatedBy", "ALTER TABLE \"Appointments\" ADD COLUMN \"CreatedBy\" TEXT NULL;"),
        ("Appointments", "UpdatedAtUtc", "ALTER TABLE \"Appointments\" ADD COLUMN \"UpdatedAtUtc\" TEXT NULL;"),
        ("Appointments", "UpdatedBy", "ALTER TABLE \"Appointments\" ADD COLUMN \"UpdatedBy\" TEXT NULL;"),
        ("Appointments", "IsDeleted", "ALTER TABLE \"Appointments\" ADD COLUMN \"IsDeleted\" INTEGER NOT NULL DEFAULT 0;"),
        ("Appointments", "DeletedAtUtc", "ALTER TABLE \"Appointments\" ADD COLUMN \"DeletedAtUtc\" TEXT NULL;"),
        ("Appointments", "DeletedBy", "ALTER TABLE \"Appointments\" ADD COLUMN \"DeletedBy\" TEXT NULL;"),
        ("Appointments", "ConcurrencyStamp", "ALTER TABLE \"Appointments\" ADD COLUMN \"ConcurrencyStamp\" TEXT NOT NULL DEFAULT '';")
    ];

    private static readonly string[] AdditiveSqliteTablesAndIndexes =
    [
        """
        CREATE TABLE IF NOT EXISTS "AuditLogs" (
            "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            "UserId" TEXT NULL,
            "UserEmail" TEXT NULL,
            "Action" TEXT NOT NULL,
            "EntityType" TEXT NOT NULL,
            "EntityId" TEXT NULL,
            "OldValuesJson" TEXT NULL,
            "NewValuesJson" TEXT NULL,
            "IpAddress" TEXT NULL,
            "CorrelationId" TEXT NULL,
            "OccurredAtUtc" TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS "StoredFiles" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "OwnerUserId" TEXT NOT NULL,
            "EntityType" TEXT NULL,
            "EntityId" TEXT NULL,
            "StorageProvider" TEXT NOT NULL,
            "BucketName" TEXT NOT NULL,
            "ObjectKey" TEXT NOT NULL,
            "OriginalFileName" TEXT NOT NULL,
            "ContentType" TEXT NOT NULL,
            "SizeBytes" INTEGER NOT NULL,
            "Sha256Hash" TEXT NOT NULL,
            "Visibility" TEXT NOT NULL,
            "ScanStatus" TEXT NOT NULL,
            "IsDeleted" INTEGER NOT NULL DEFAULT 0,
            "DeletedAtUtc" TEXT NULL,
            "DeletedBy" TEXT NULL,
            "CreatedAtUtc" TEXT NOT NULL,
            "CreatedBy" TEXT NULL,
            "ConcurrencyStamp" TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS "OutboxMessages" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "Type" TEXT NOT NULL,
            "PayloadJson" TEXT NOT NULL,
            "IdempotencyKey" TEXT NOT NULL,
            "Status" TEXT NOT NULL,
            "RetryCount" INTEGER NOT NULL DEFAULT 0,
            "MaxRetries" INTEGER NOT NULL DEFAULT 5,
            "NextAttemptAtUtc" TEXT NOT NULL,
            "ProcessedAtUtc" TEXT NULL,
            "DeadLetteredAtUtc" TEXT NULL,
            "LastError" TEXT NULL,
            "CreatedAtUtc" TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS "ClinicSettings" (
            "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            "Key" TEXT NOT NULL,
            "Value" TEXT NOT NULL,
            "IsSecret" INTEGER NOT NULL DEFAULT 0,
            "UpdatedAtUtc" TEXT NOT NULL,
            "UpdatedBy" TEXT NULL,
            "ConcurrencyStamp" TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS "DataProtectionKeys" (
            "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
            "FriendlyName" TEXT NULL,
            "Xml" TEXT NULL
        );
        """,
        "CREATE INDEX IF NOT EXISTS \"IX_Clients_Phone_Active\" ON \"Clients\" (\"Phone\") WHERE \"IsDeleted\" = 0;",
        "CREATE INDEX IF NOT EXISTS \"IX_Clients_CreatedAt\" ON \"Clients\" (\"CreatedAt\");",
        "CREATE INDEX IF NOT EXISTS \"IX_Therapists_IsActive\" ON \"Therapists\" (\"IsActive\");",
        "CREATE INDEX IF NOT EXISTS \"IX_IntakeForms_ClientId\" ON \"IntakeForms\" (\"ClientId\");",
        "CREATE INDEX IF NOT EXISTS \"IX_Consultations_Client_Date\" ON \"Consultations\" (\"ClientId\", \"ConsultationDate\");",
        "CREATE INDEX IF NOT EXISTS \"IX_TreatmentPlans_Status\" ON \"TreatmentPlans\" (\"Status\");",
        "CREATE INDEX IF NOT EXISTS \"IX_TreatmentPlans_ClientId\" ON \"TreatmentPlans\" (\"ClientId\");",
        "CREATE INDEX IF NOT EXISTS \"IX_Appointments_Date_Therapist\" ON \"Appointments\" (\"AppointmentDate\", \"TherapistId\");",
        "CREATE INDEX IF NOT EXISTS \"IX_Appointments_Status\" ON \"Appointments\" (\"Status\");",
        "CREATE INDEX IF NOT EXISTS \"IX_AuditLogs_OccurredAtUtc\" ON \"AuditLogs\" (\"OccurredAtUtc\");",
        "CREATE INDEX IF NOT EXISTS \"IX_AuditLogs_Entity\" ON \"AuditLogs\" (\"EntityType\", \"EntityId\");",
        "CREATE INDEX IF NOT EXISTS \"IX_StoredFiles_Owner_Entity\" ON \"StoredFiles\" (\"OwnerUserId\", \"EntityType\", \"EntityId\");",
        "CREATE UNIQUE INDEX IF NOT EXISTS \"UX_OutboxMessages_IdempotencyKey\" ON \"OutboxMessages\" (\"IdempotencyKey\");",
        "CREATE INDEX IF NOT EXISTS \"IX_OutboxMessages_Status_NextAttempt\" ON \"OutboxMessages\" (\"Status\", \"NextAttemptAtUtc\");",
        "CREATE UNIQUE INDEX IF NOT EXISTS \"UX_ClinicSettings_Key\" ON \"ClinicSettings\" (\"Key\");"
    ];

    public static async Task InitializeAsync(
        PhysioDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        TimeProvider timeProvider,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsSqlite())
        {
            await context.Database.EnsureCreatedAsync(cancellationToken);
            await ApplyAdditiveSqliteUpgradeAsync(context, logger, cancellationToken);
        }
        else
        {
            await context.Database.MigrateAsync(cancellationToken);
        }

        // 1. Idempotently seed Roles & Role Permission Claims
        foreach (var roleName in ClinicRoles.All)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                role = new IdentityRole(roleName);
                await roleManager.CreateAsync(role);
            }

            var existingClaims = await roleManager.GetClaimsAsync(role);
            var existingPerms = existingClaims
                .Where(c => c.Type == Permissions.ClaimType)
                .Select(c => c.Value)
                .ToHashSet(StringComparer.Ordinal);

            foreach (var permission in Permissions.GetDefaultPermissionsForRole(roleName))
            {
                if (!existingPerms.Contains(permission))
                {
                    await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, permission));
                }
            }
        }

        var nowUtc = timeProvider.GetUtcNow();

        // 2. Seed Demo Therapist if none exists
        List<Therapist> therapists;
        if (!await context.Therapists.AnyAsync(cancellationToken))
        {
            var defaultTherapist = new Therapist
            {
                FullName = "د. فراس الخالدي",
                Title = "استشاري أول علاج طبيعي وتأهيل رياضي",
                Specialization = "إصابات الملاعب والعمود الفقري والتأهيل الحركي",
                Phone = "+962 7 9123 4567",
                Email = "doctor@physioflow.com",
                ColorTag = "#0f766e",
                IsActive = true,
                CreatedAtUtc = nowUtc,
                CreatedBy = "seeder",
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            };
            context.Therapists.Add(defaultTherapist);
            await context.SaveChangesAsync(cancellationToken);
            therapists = [defaultTherapist];
        }
        else
        {
            therapists = await context.Therapists.ToListAsync(cancellationToken);
        }

        // 3. Seed 3 Core Demo Accounts (idempotent)
        await EnsureUserAsync(
            userManager,
            "admin@physioflow.com",
            "Admin@123",
            "د. عمر العدوان",
            "المدير العام والمسؤول الطبي",
            ClinicRoles.Admin,
            null,
            nowUtc);

        await EnsureUserAsync(
            userManager,
            "reception@physioflow.com",
            "Recep@123",
            "ديمة الزعبي",
            "مسؤولة الاستقبال وتنسيق المواعيد",
            ClinicRoles.Receptionist,
            null,
            nowUtc);

        await EnsureUserAsync(
            userManager,
            "doctor@physioflow.com",
            "Doctor@123",
            "د. فراس الخالدي",
            "استشاري أول علاج طبيعي وتأهيل رياضي",
            ClinicRoles.Doctor,
            therapists.FirstOrDefault()?.Id,
            nowUtc);
    }

    private static async Task EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        string fullName,
        string roleTitle,
        string role,
        int? therapistId,
        DateTimeOffset nowUtc)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is not null)
        {
            return;
        }

        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            RoleTitle = roleTitle,
            TherapistId = therapistId,
            PreferredLanguage = "ar",
            TimeZoneId = "Asia/Amman",
            IsActive = true,
            EmailConfirmed = true,
            CreatedAt = nowUtc.UtcDateTime
        };

        var result = await userManager.CreateAsync(user, password);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(user, role);
        }
    }

    private static async Task ApplyAdditiveSqliteUpgradeAsync(
        PhysioDbContext context,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var conn = context.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync(cancellationToken);
        }

        // Read existing columns per table once
        var columnsByTable = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var distinctTables = AdditiveSqliteColumns.Select(x => x.Table).Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var table in distinctTables)
        {
            using var pragma = conn.CreateCommand();
            pragma.CommandText = $"PRAGMA table_info(\"{table}\");";
            using var reader = await pragma.ExecuteReaderAsync(cancellationToken);
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (await reader.ReadAsync(cancellationToken))
            {
                set.Add(reader.GetString(1));
            }
            columnsByTable[table] = set;
        }

        foreach (var (table, column, alterSql) in AdditiveSqliteColumns)
        {
            if (columnsByTable.TryGetValue(table, out var existing) && existing.Count > 0 && !existing.Contains(column))
            {
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = alterSql;
                await alterCmd.ExecuteNonQueryAsync(cancellationToken);
                logger.LogInformation("Applied additive schema upgrade: {Table}.{Column}", table, column);
            }
        }

        foreach (var ddl in AdditiveSqliteTablesAndIndexes)
        {
            using var ddlCmd = conn.CreateCommand();
            ddlCmd.CommandText = ddl;
            await ddlCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        // Ensure existing rows have a non-empty ConcurrencyStamp
        foreach (var table in new[] { "Clients", "Therapists", "IntakeForms", "Consultations", "TreatmentPlans", "Appointments" })
        {
            using var stampCmd = conn.CreateCommand();
            stampCmd.CommandText = $"UPDATE \"{table}\" SET \"ConcurrencyStamp\" = lower(hex(randomblob(16))) WHERE \"ConcurrencyStamp\" = '' OR \"ConcurrencyStamp\" IS NULL;";
            await stampCmd.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
