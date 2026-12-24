using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace TSQR.Autheo.WebApi.Security;

public enum ServiceCaller
{
    Gateway,
    Identity,
}

/// <summary>
/// Finds the internal service that sent a request from its own credential.
/// </summary>
public sealed class ServiceCallerAuthenticator(IOptions<ServiceCredentialOptions> options)
{
    public const string HeaderName = "X-Service-Credential";

    public ServiceCaller? Authenticate(HttpRequest request)
    {
        var provided = request.Headers[HeaderName].ToString();
        if (Matches(provided, options.Value.Gateway))
            return ServiceCaller.Gateway;
        if (Matches(provided, options.Value.Identity))
            return ServiceCaller.Identity;

        return null;
    }

    private static bool Matches(string provided, string expected) =>
        !string.IsNullOrWhiteSpace(expected)
        && CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
