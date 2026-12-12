using TSQR.Common.Errors;

namespace TSQR.Autheo.Application.Errors;

public sealed record DependencyUnavailableError(string Code, string Message) : Error(Code, Message);
