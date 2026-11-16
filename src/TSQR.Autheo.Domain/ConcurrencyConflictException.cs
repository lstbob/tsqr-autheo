using TSQR.Common.Exceptions;

namespace TSQR.Autheo.Domain;

/// <summary>
/// Raised when an update targets a row whose version no longer matches the
/// version that was loaded. The shared WebApi exception handler maps this to
/// HTTP 409.
/// </summary>
public sealed class ConcurrencyConflictException(string entityName)
    : Exception($"The {entityName} record was modified by another request. Reload and retry."),
      IConcurrencyConflictException
{
    public string EntityName { get; } = entityName;
}
