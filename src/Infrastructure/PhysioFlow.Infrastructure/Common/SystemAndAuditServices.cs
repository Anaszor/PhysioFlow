using System.Text.Json;
using PhysioFlow.Application.Common.Interfaces;
using PhysioFlow.Domain.Entities;
using PhysioFlow.Infrastructure.Persistence;

namespace PhysioFlow.Infrastructure.Common;

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    private readonly TimeProvider _timeProvider;

    public SystemDateTimeProvider(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public DateTimeOffset UtcNow => _timeProvider.GetUtcNow();
    public DateOnly TodayUtc => DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
}

public sealed class AuditLogger : IAuditLogger
{
    private static readonly string[] SensitiveKeys =
    [
        "password", "token", "secret", "apikey", "apitoken", "hash", "recovery", "signature"
    ];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false
    };

    private readonly PhysioDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _dateTime;

    public AuditLogger(PhysioDbContext context, ICurrentUser currentUser, IDateTimeProvider dateTime)
    {
        _context = context;
        _currentUser = currentUser;
        _dateTime = dateTime;
    }

    public async Task LogAsync(
        string action,
        string entityType,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        string? explicitUserId = null,
        string? explicitUserEmail = null,
        CancellationToken cancellationToken = default)
    {
        var log = new AuditLog
        {
            UserId = explicitUserId ?? _currentUser.UserId,
            UserEmail = explicitUserEmail ?? _currentUser.Email,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OldValuesJson = SerializeMasked(oldValues),
            NewValuesJson = SerializeMasked(newValues),
            IpAddress = _currentUser.IpAddress,
            CorrelationId = _currentUser.CorrelationId,
            OccurredAtUtc = _dateTime.UtcNow
        };

        _context.AuditLogs.Add(log);
        await _context.SaveChangesAsync(cancellationToken);
    }

    private static string? SerializeMasked(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var json = JsonSerializer.Serialize(value, SerializerOptions);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            return json;
        }

        var masked = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var isSensitive = SensitiveKeys.Any(k => prop.Name.Contains(k, StringComparison.OrdinalIgnoreCase));
            masked[prop.Name] = isSensitive ? "***MASKED***" : prop.Value.Clone();
        }

        return JsonSerializer.Serialize(masked, SerializerOptions);
    }
}
