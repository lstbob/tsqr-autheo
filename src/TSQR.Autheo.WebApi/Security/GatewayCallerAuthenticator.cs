using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace TSQR.Autheo.WebApi.Security;

/// <summary>
/// Checks that the gateway sent a request, from its own credential.
/// </summary>
public sealed class GatewayCallerAuthenticator(IOptions<ServiceCredentialOptions> options)
{
    public const string HeaderName = "X-Service-Credential";

    public bool IsAuthenticated(HttpRequest request)
    {
        var expected = options.Value.Gateway;
        return !string.IsNullOrWhiteSpace(expected)
               && CryptographicOperations.FixedTimeEquals(
                   SHA256.HashData(Encoding.UTF8.GetBytes(request.Headers[HeaderName].ToString())),
                   SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
