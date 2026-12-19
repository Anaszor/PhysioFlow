using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Domain.Common;

namespace PhysioFlow.Infrastructure.Persistence.Interceptors;

public sealed class AuditableEntityInterceptor : SaveChangesInterceptor
{
    private readonly IDateTimeProvider _dateTime;
    private readonly ICurrentUser _currentUser;

    public AuditableEntityInterceptor(IDateTimeProvider dateTime, ICurrentUser currentUser)
    {
        _dateTime = dateTime;
        _currentUser = currentUser;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyAuditAndSoftDelete(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditAndSoftDelete(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyAuditAndSoftDelete(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var nowUtc = _dateTime.UtcNow;
        var actor = _currentUser.UserId ?? "system";

        foreach (var entry in context.ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAtUtc == default)
                {
                    entry.Entity.CreatedAtUtc = nowUtc;
                }
                entry.Entity.CreatedBy ??= actor;
                if (string.IsNullOrWhiteSpace(entry.Entity.ConcurrencyStamp))
                {
                    entry.Entity.ConcurrencyStamp = Guid.NewGuid().ToString("N");
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = nowUtc;
                entry.Entity.UpdatedBy = actor;
                entry.Entity.ConcurrencyStamp = Guid.NewGuid().ToString("N");
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<ISoftDelete>())
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
                entry.Entity.DeletedAtUtc = nowUtc;
                entry.Entity.DeletedBy = actor;

                if (entry.Entity is IHasConcurrencyToken concurrent)
                {
                    concurrent.ConcurrencyStamp = Guid.NewGuid().ToString("N");
                }
            }
        }
    }
}
