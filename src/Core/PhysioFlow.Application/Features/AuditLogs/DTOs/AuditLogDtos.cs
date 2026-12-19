using PhysioFlow.Application.Common.Models;

namespace PhysioFlow.Application.Features.AuditLogs;

public sealed record AuditLogItemDto(
    long Id,
    string? UserEmail,
    string Action,
    string EntityType,
    string? EntityId,
    string? OldValuesJson,
    string? NewValuesJson,
    string? IpAddress,
    string? CorrelationId,
    DateTimeOffset OccurredAtUtc);

public interface IAuditLogService
{
    Task<PagedResult<AuditLogItemDto>> GetAuditLogsAsync(string? action, string? entityType, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default);
}
