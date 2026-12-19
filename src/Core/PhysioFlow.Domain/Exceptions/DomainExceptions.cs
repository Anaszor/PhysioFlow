namespace PhysioFlow.Domain.Exceptions;

public class DomainException : Exception
{
    public string ErrorCode { get; }

    public DomainException(string message, string errorCode = "domain_error")
        : base(message)
    {
        ErrorCode = errorCode;
    }
}

public sealed class NotFoundException : DomainException
{
    public NotFoundException(string entityName, object key)
        : base($"{entityName} ({key}) was not found.", "not_found")
    {
    }
}

public sealed class ForbiddenAccessException : DomainException
{
    public ForbiddenAccessException(string message = "Access denied.")
        : base(message, "forbidden")
    {
    }
}

public sealed class ConcurrencyConflictException : DomainException
{
    public ConcurrencyConflictException(string message = "The record was modified by another user. Please refresh and try again.")
        : base(message, "concurrency_conflict")
    {
    }
}
