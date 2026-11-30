using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.E2E.Support;

public sealed class JwtSigningKeyState
{
    public string Environment { get; set; } = "Production";

    public Dictionary<string, string> Settings { get; } = new();

    public JwtOptions Options { get; } = new()
    {
        Issuer = "tsqr-autheo",
        Audience = "tsqr-services",
        UserAudience = "tsqr-services",
        ServiceAudiences = "tsqr-autheo",
        ExchangeSourceAudiences = "tsqr-services",
        AccessTokenExpirationMinutes = 15,
    };

    public Exception? StartupError { get; set; }

    public ValidateOptionsResult? ValidationResult { get; set; }

    public Exception? CreationError { get; set; }
}
