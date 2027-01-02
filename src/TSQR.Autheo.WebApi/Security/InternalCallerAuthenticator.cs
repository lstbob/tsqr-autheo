using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace TSQR.Autheo.WebApi.Security;

public sealed class InternalCallerAuthenticator(IOptions<InternalApiOptions> options)
{
    public const string HeaderName = "X-Internal-Api-Key";

    public bool IsAuthenticated(HttpRequest request)
    {
        var expected = options.Value.Key;
        return !string.IsNullOrWhiteSpace(expected)
               && CryptographicOperations.FixedTimeEquals(
                   SHA256.HashData(Encoding.UTF8.GetBytes(request.Headers[HeaderName].ToString())),
                   SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
