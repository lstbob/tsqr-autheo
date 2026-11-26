using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace TSQR.Autheo.Application.Services;

public sealed record JwksKey(
    [property: JsonPropertyName("kty")] string Kty,
    [property: JsonPropertyName("use")] string Use,
    [property: JsonPropertyName("kid")] string Kid,
    [property: JsonPropertyName("alg")] string Alg,
    [property: JsonPropertyName("n")] string N,
    [property: JsonPropertyName("e")] string E);

public interface IJwksService
{
    IReadOnlyList<JwksKey> GetKeys();
}

/// <summary>
/// Publishes the public half of every key in the configured signing key ring.
/// The key material is loaded once and the RSA instances are released after
/// the detached JWK values have been created.
/// </summary>
public sealed class JwksService : IJwksService
{
    private readonly IReadOnlyList<JwksKey> _keys;

    public JwksService(IOptions<JwtOptions> options)
    {
        using var material = JwtKeyMaterial.Create(options.Value);
        _keys = material.Jwks;
    }

    public IReadOnlyList<JwksKey> GetKeys() => _keys;
}
