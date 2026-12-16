namespace YuktiraERP.Core.Exceptions;

public enum DomainErrorKind
{
    NotFound,
    Conflict,
    Validation,
    Forbidden,
    Transient
}

/// <summary>
/// Typed domain error mapped consistently to RFC 7807 ProblemDetails HTTP status codes
/// (NotFound -> 404, Conflict -> 409, Validation -> 400, Forbidden -> 403, Transient -> 503).
/// </summary>
public sealed class DomainErrorException : Exception
{
    public DomainErrorKind Kind { get; }
    public string ErrorCode { get; }

    public DomainErrorException(DomainErrorKind kind, string message, string? errorCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? kind.ToString().ToUpperInvariant() : errorCode;
    }
}
