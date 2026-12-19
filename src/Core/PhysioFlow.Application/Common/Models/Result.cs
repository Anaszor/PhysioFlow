namespace PhysioFlow.Application.Common.Models;

public class Result
{
    public bool Succeeded { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];

    public static Result Success() => new() { Succeeded = true };

    public static Result Failure(string message, string errorCode = "validation_error", IReadOnlyList<string>? errors = null) =>
        new()
        {
            Succeeded = false,
            ErrorCode = errorCode,
            ErrorMessage = message,
            Errors = errors ?? [message]
        };
}

public sealed class Result<T> : Result
{
    public T? Value { get; init; }

    public static Result<T> Success(T value) => new() { Succeeded = true, Value = value };

    public new static Result<T> Failure(string message, string errorCode = "validation_error", IReadOnlyList<string>? errors = null) =>
        new()
        {
            Succeeded = false,
            ErrorCode = errorCode,
            ErrorMessage = message,
            Errors = errors ?? [message]
        };
}

public sealed class PagedResult<T>
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;

    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = DefaultPageSize;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
    public bool HasPreviousPage => Page > 1;
    public bool HasNextPage => Page < TotalPages;

    public static (int page, int pageSize) Normalize(int page, int pageSize)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize <= 0 ? DefaultPageSize : pageSize, 1, MaxPageSize);
        return (safePage, safeSize);
    }
}
