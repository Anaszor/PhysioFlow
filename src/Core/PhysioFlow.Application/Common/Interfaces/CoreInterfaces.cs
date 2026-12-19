using PhysioFlow.Domain.Entities;

namespace PhysioFlow.Application.Common.Interfaces;

public interface ICurrentUser
{
    string? UserId { get; }
    string? Email { get; }
    string? FullName { get; }
    int? TherapistId { get; }
    bool IsAuthenticated { get; }
    string? IpAddress { get; }
    string? CorrelationId { get; }
    bool IsInRole(string role);
    bool HasPermission(string permission);
}

public interface IDateTimeProvider
{
    DateTimeOffset UtcNow { get; }
    DateOnly TodayUtc { get; }
}

public interface IAuditLogger
{
    Task LogAsync(
        string action,
        string entityType,
        string? entityId = null,
        object? oldValues = null,
        object? newValues = null,
        string? explicitUserId = null,
        string? explicitUserEmail = null,
        CancellationToken cancellationToken = default);
}

public sealed record FileUploadDescriptor(
    string FileName,
    string ContentType,
    long Length,
    Stream Content);

public sealed record FileStreamResult(
    Stream Content,
    string ContentType,
    string DownloadFileName);

public interface IFileStorage
{
    Task<StoredFile> SaveValidatedImageAsync(
        FileUploadDescriptor file,
        string ownerUserId,
        string entityType,
        string entityId,
        long maxBytes,
        CancellationToken cancellationToken = default);

    Task<StoredFile> SaveValidatedDataUriPngAsync(
        string dataUri,
        string ownerUserId,
        string entityType,
        string entityId,
        long maxBytes,
        CancellationToken cancellationToken = default);

    Task<FileStreamResult?> OpenAuthorizedReadAsync(
        Guid fileId,
        CancellationToken cancellationToken = default);

    Task SoftDeleteAsync(
        Guid fileId,
        CancellationToken cancellationToken = default);
}
