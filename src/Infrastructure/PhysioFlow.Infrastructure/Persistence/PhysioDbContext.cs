using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Infrastructure.Identity;

namespace PhysioFlow.Infrastructure.Persistence;

public class PhysioDbContext : IdentityDbContext<ApplicationUser>, IDataProtectionKeyContext
{
    public PhysioDbContext(DbContextOptions<PhysioDbContext> options) : base(options)
    {
    }

    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Therapist> Therapists => Set<Therapist>();
    public DbSet<IntakeForm> IntakeForms => Set<IntakeForm>();
    public DbSet<Consultation> Consultations => Set<Consultation>();
    public DbSet<TreatmentPlan> TreatmentPlans => Set<TreatmentPlan>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ClinicSetting> ClinicSettings => Set<ClinicSetting>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // SQLite stores DateTimeOffset cleanly as ISO-8601 UTC strings for reliable ORDER BY and comparisons.
        if (Database.IsSqlite())
        {
            var dtoConverter = new ValueConverter<DateTimeOffset, string>(
                v => v.ToUniversalTime().ToString("O"),
                v => DateTimeOffset.Parse(v));

            var nullableDtoConverter = new ValueConverter<DateTimeOffset?, string?>(
                v => v.HasValue ? v.Value.ToUniversalTime().ToString("O") : null,
                v => string.IsNullOrWhiteSpace(v) ? null : DateTimeOffset.Parse(v));

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(DateTimeOffset))
                    {
                        property.SetValueConverter(dtoConverter);
                    }
                    else if (property.ClrType == typeof(DateTimeOffset?))
                    {
                        property.SetValueConverter(nullableDtoConverter);
                    }
                }
            }
        }

        // ApplicationUser
        modelBuilder.Entity<ApplicationUser>(b =>
        {
            b.HasQueryFilter(u => !u.IsDeleted);
            b.Property(u => u.PreferredLanguage).HasMaxLength(10).HasDefaultValue("ar");
            b.Property(u => u.TimeZoneId).HasMaxLength(64).HasDefaultValue("Asia/Amman");
            b.HasOne(u => u.Therapist)
                .WithMany()
                .HasForeignKey(u => u.TherapistId)
                .OnDelete(DeleteBehavior.SetNull);
            b.HasOne(u => u.AvatarFile)
                .WithMany()
                .HasForeignKey(u => u.AvatarFileId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // Client
        modelBuilder.Entity<Client>(b =>
        {
            b.Property(e => e.CreatedAtUtc).HasColumnName("CreatedAt");
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.Property(e => e.FullName).IsRequired().HasMaxLength(100);
            b.Property(e => e.Phone).IsRequired().HasMaxLength(32);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => e.Phone).HasFilter("IsDeleted = 0").HasDatabaseName("IX_Clients_Phone_Active");
            b.HasIndex(e => e.CreatedAtUtc).HasDatabaseName("IX_Clients_CreatedAt");

            b.HasMany(c => c.IntakeForms)
                .WithOne(i => i.Client)
                .HasForeignKey(i => i.ClientId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasMany(c => c.Consultations)
                .WithOne(c => c.Client)
                .HasForeignKey(c => c.ClientId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasMany(c => c.TreatmentPlans)
                .WithOne(t => t.Client)
                .HasForeignKey(t => t.ClientId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasMany(c => c.Appointments)
                .WithOne(a => a.Client)
                .HasForeignKey(a => a.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Therapist
        modelBuilder.Entity<Therapist>(b =>
        {
            b.Property(e => e.CreatedAtUtc).HasColumnName("CreatedAt");
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.Property(e => e.FullName).IsRequired().HasMaxLength(120);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => e.IsActive).HasDatabaseName("IX_Therapists_IsActive");

            b.HasMany(t => t.Appointments)
                .WithOne(a => a.Therapist)
                .HasForeignKey(a => a.TherapistId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // IntakeForm
        modelBuilder.Entity<IntakeForm>(b =>
        {
            b.Property(e => e.CreatedAtUtc).HasColumnName("CreatedAt");
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => e.ClientId).HasDatabaseName("IX_IntakeForms_ClientId");
        });

        // Consultation
        modelBuilder.Entity<Consultation>(b =>
        {
            b.Property(e => e.CreatedAtUtc).HasColumnName("CreatedAt");
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => new { e.ClientId, e.ConsultationDate }).HasDatabaseName("IX_Consultations_Client_Date");
        });

        // TreatmentPlan
        modelBuilder.Entity<TreatmentPlan>(b =>
        {
            b.Property(e => e.CreatedAtUtc).HasColumnName("CreatedAt");
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => e.Status).HasDatabaseName("IX_TreatmentPlans_Status");
            b.HasIndex(e => e.ClientId).HasDatabaseName("IX_TreatmentPlans_ClientId");

            b.HasMany(tp => tp.Appointments)
                .WithOne(a => a.TreatmentPlan)
                .HasForeignKey(a => a.TreatmentPlanId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // Appointment
        modelBuilder.Entity<Appointment>(b =>
        {
            b.Property(e => e.CreatedAtUtc).HasColumnName("CreatedAt");
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => new { e.AppointmentDate, e.TherapistId }).HasDatabaseName("IX_Appointments_Date_Therapist");
            b.HasIndex(e => e.Status).HasDatabaseName("IX_Appointments_Status");
            b.HasOne(e => e.PatientSignatureFile)
                .WithMany()
                .HasForeignKey(e => e.PatientSignatureFileId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // AuditLog (Append-only)
        modelBuilder.Entity<AuditLog>(b =>
        {
            b.HasKey(e => e.Id);
            b.Property(e => e.Action).IsRequired().HasMaxLength(100);
            b.Property(e => e.EntityType).IsRequired().HasMaxLength(100);
            b.Property(e => e.EntityId).HasMaxLength(128);
            b.Property(e => e.IpAddress).HasMaxLength(64);
            b.Property(e => e.CorrelationId).HasMaxLength(64);
            b.HasIndex(e => e.OccurredAtUtc).HasDatabaseName("IX_AuditLogs_OccurredAtUtc");
            b.HasIndex(e => new { e.EntityType, e.EntityId }).HasDatabaseName("IX_AuditLogs_Entity");
        });

        // StoredFile
        modelBuilder.Entity<StoredFile>(b =>
        {
            b.HasKey(e => e.Id);
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.Property(e => e.ObjectKey).IsRequired().HasMaxLength(512);
            b.Property(e => e.Sha256Hash).IsRequired().HasMaxLength(64);
            b.HasQueryFilter(e => !e.IsDeleted);
            b.HasIndex(e => new { e.OwnerUserId, e.EntityType, e.EntityId }).HasDatabaseName("IX_StoredFiles_Owner_Entity");
        });

        // OutboxMessage
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.HasKey(e => e.Id);
            b.Property(e => e.Type).IsRequired().HasMaxLength(100);
            b.Property(e => e.Status).IsRequired().HasMaxLength(32);
            b.Property(e => e.IdempotencyKey).IsRequired().HasMaxLength(128);
            b.HasIndex(e => e.IdempotencyKey).IsUnique().HasDatabaseName("UX_OutboxMessages_IdempotencyKey");
            b.HasIndex(e => new { e.Status, e.NextAttemptAtUtc }).HasDatabaseName("IX_OutboxMessages_Status_NextAttempt");
        });

        // ClinicSetting
        modelBuilder.Entity<ClinicSetting>(b =>
        {
            b.HasKey(e => e.Id);
            b.Property(e => e.Key).IsRequired().HasMaxLength(128);
            b.Property(e => e.ConcurrencyStamp).IsConcurrencyToken().HasMaxLength(64);
            b.HasIndex(e => e.Key).IsUnique().HasDatabaseName("UX_ClinicSettings_Key");
        });
    }
}
