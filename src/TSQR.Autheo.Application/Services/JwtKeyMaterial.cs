using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Builds the signing and validation material for autheo access tokens. RSA
/// private-key configuration selects RS256; the symmetric key is allowed only
/// when <see cref="JwtOptions.AllowSymmetricKey"/> is set.
/// </summary>
internal static class JwtKeyMaterial
{
    public const int MinimumRsaKeySizeBits = 2048;

    public static JwtSigningMaterial Create(JwtOptions options)
    {
        var privatePem = ResolvePem(
            options.PrivateKey,
            options.PrivateKeyBase64,
            options.PrivateKeyPath,
            "JWT private key");

        if (privatePem is not null)
            return CreateRsaMaterial(options, privatePem);

        if (!options.AllowSymmetricKey)
        {
            throw new InvalidOperationException(
                "JWT signing requires an RSA private key outside Development. Configure Jwt:PrivateKey, Jwt:PrivateKeyBase64 or Jwt:PrivateKeyPath.");
        }

        if (string.IsNullOrWhiteSpace(options.Key) || options.Key.Length < 32)
        {
            throw new InvalidOperationException(
                "JWT signing is not configured. Provide an RSA private key or a symmetric key of at least 32 characters.");
        }

        var symmetricKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
        return new JwtSigningMaterial(
            new SigningCredentials(symmetricKey, SecurityAlgorithms.HmacSha256),
            CreateValidationParameters(
                options,
                [symmetricKey],
                SecurityAlgorithms.HmacSha256,
                requireKeyId: false),
            privateRsa: null,
            publicRsas: [],
            jwks: []);
    }

    private static JwtSigningMaterial CreateRsaMaterial(
        JwtOptions options,
        string privatePem)
    {
        var privateRsa = ImportRsa(privatePem, "JWT private key", requirePrivate: true);
        var publicRsas = new List<RSA>();

        try
        {
            var activeKeyId = string.IsNullOrWhiteSpace(options.KeyId)
                ? JwtOptions.DefaultKeyId
                : options.KeyId.Trim();

            var keyRing = ResolveKeyRing(
                options,
                privateRsa,
                activeKeyId,
                publicRsas);

            if (!keyRing.TryGetValue(activeKeyId, out var activePublicKey))
            {
                throw new InvalidOperationException(
                    $"Jwt:KeyId '{activeKeyId}' must be present in Jwt:PublicKeys.");
            }

            EnsurePublicKeyMatches(privateRsa, activePublicKey);

            var signingKey = new RsaSecurityKey(privateRsa) { KeyId = activeKeyId };
            var orderedRing = keyRing
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToArray();
            var validationKeys = orderedRing
                .Select(pair => (SecurityKey)new RsaSecurityKey(pair.Value) { KeyId = pair.Key })
                .ToArray();
            var jwks = orderedRing
                .Select(pair => CreateJwksKey(pair.Key, pair.Value))
                .ToArray();

            return new JwtSigningMaterial(
                new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256)
                {
                    CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
                },
                CreateValidationParameters(
                    options,
                    validationKeys,
                    SecurityAlgorithms.RsaSha256,
                    requireKeyId: true),
                privateRsa,
                publicRsas,
                jwks);
        }
        catch
        {
            privateRsa.Dispose();
            foreach (var publicRsa in publicRsas)
                publicRsa.Dispose();
            throw;
        }
    }

    private static IReadOnlyDictionary<string, RSA> ResolveKeyRing(
        JwtOptions options,
        RSA privateRsa,
        string activeKeyId,
        List<RSA> publicRsas)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicKeys))
        {
            var keyRing = ParsePublicKeyRing(options.PublicKeys);
            foreach (var rsa in keyRing.Values)
                publicRsas.Add(rsa);

            // The single PublicKey settings remain the compatibility path. When
            // both are configured, the single key must describe the active key
            // in the ring so a stale value cannot silently disagree with JWKS.
            var singlePublicPem = ResolvePem(
                options.PublicKey,
                options.PublicKeyBase64,
                options.PublicKeyPath,
                "JWT public key");
            if (singlePublicPem is not null)
            {
                var singlePublicRsa = ImportPublicRsa(singlePublicPem, "JWT public key");
                publicRsas.Add(singlePublicRsa);
                if (keyRing.TryGetValue(activeKeyId, out var activePublicKey)
                    && !PublicKeysMatch(activePublicKey, singlePublicRsa))
                {
                    throw new InvalidOperationException(
                        "JWT public key does not match the active key in Jwt:PublicKeys.");
                }
            }

            return keyRing;
        }

        var publicPem = ResolvePem(
            options.PublicKey,
            options.PublicKeyBase64,
            options.PublicKeyPath,
            "JWT public key");

        RSA publicRsa;
        if (publicPem is not null)
        {
            publicRsa = ImportPublicRsa(publicPem, "JWT public key");
        }
        else
        {
            publicRsa = RSA.Create();
            publicRsa.ImportParameters(privateRsa.ExportParameters(includePrivateParameters: false));
        }

        publicRsas.Add(publicRsa);
        return new Dictionary<string, RSA>(StringComparer.Ordinal)
        {
            [activeKeyId] = publicRsa,
        };
    }

    private static IReadOnlyDictionary<string, RSA> ParsePublicKeyRing(string value)
    {
        var keyRing = new Dictionary<string, RSA>(StringComparer.Ordinal);

        try
        {
            foreach (var entry in value.Split(
                         ';',
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var separator = entry.IndexOf('=');
                if (separator <= 0 || separator == entry.Length - 1)
                {
                    throw new InvalidOperationException(
                        "Jwt:PublicKeys entries must use the format 'kid=base64Pem' separated by semicolons.");
                }

                var kid = entry[..separator].Trim();
                var encodedPem = entry[(separator + 1)..].Trim();
                if (kid.Length == 0 || encodedPem.Length == 0)
                {
                    throw new InvalidOperationException(
                        "Jwt:PublicKeys entries must include a non-empty key id and base64 PEM value.");
                }

                if (keyRing.ContainsKey(kid))
                {
                    throw new InvalidOperationException(
                        $"Jwt:PublicKeys contains the duplicate key id '{kid}'.");
                }

                string pem;
                try
                {
                    pem = Encoding.UTF8.GetString(Convert.FromBase64String(encodedPem));
                }
                catch (FormatException ex)
                {
                    throw new InvalidOperationException(
                        $"Jwt:PublicKeys entry '{kid}' is not valid base64.",
                        ex);
                }

                keyRing[kid] = ImportPublicRsa(pem, $"JWT public key '{kid}'");
            }

            if (keyRing.Count == 0)
            {
                throw new InvalidOperationException(
                    "Jwt:PublicKeys must contain at least one 'kid=base64Pem' entry.");
            }

            return keyRing;
        }
        catch
        {
            foreach (var key in keyRing.Values)
                key.Dispose();
            throw;
        }
    }

    private static TokenValidationParameters CreateValidationParameters(
        JwtOptions options,
        IReadOnlyList<SecurityKey> keys,
        string algorithm,
        bool requireKeyId)
    {
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKey = keys[0],
            IssuerSigningKeys = keys,
            ValidAlgorithms = [algorithm],
            ClockSkew = TimeSpan.Zero,
        };

        if (requireKeyId)
        {
            var keysByKid = new Dictionary<string, SecurityKey>(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                if (!string.IsNullOrWhiteSpace(key.KeyId))
                    keysByKid[key.KeyId] = key;
            }

            parameters.IssuerSigningKeyResolver = (_, _, kid, _) =>
                kid is not null && keysByKid.TryGetValue(kid, out var key)
                    ? [key]
                    : Array.Empty<SecurityKey>();
        }

        return parameters;
    }

    private static JwksKey CreateJwksKey(string kid, RSA rsa)
    {
        var parameters = rsa.ExportParameters(includePrivateParameters: false);
        return new JwksKey(
            "RSA",
            "sig",
            kid,
            SecurityAlgorithms.RsaSha256,
            Base64UrlEncoder.Encode(parameters.Modulus!),
            Base64UrlEncoder.Encode(parameters.Exponent!));
    }

    private static RSA ImportPublicRsa(string pem, string label)
    {
        if (pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{label} must contain a public key, not a private key.");
        }

        return ImportRsa(pem, label, requirePrivate: false);
    }

    private static RSA ImportRsa(string pem, string label, bool requirePrivate)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(pem);
        }
        catch (Exception ex)
        {
            rsa.Dispose();
            throw new InvalidOperationException(
                $"{label} is not a valid PEM RSA key.",
                ex);
        }

        if (rsa.KeySize < MinimumRsaKeySizeBits)
        {
            var keySize = rsa.KeySize;
            rsa.Dispose();
            throw new InvalidOperationException(
                $"{label} must be at least {MinimumRsaKeySizeBits} bits (configured: {keySize}).");
        }

        if (requirePrivate)
        {
            try
            {
                _ = rsa.ExportParameters(includePrivateParameters: true);
            }
            catch (CryptographicException ex)
            {
                rsa.Dispose();
                throw new InvalidOperationException(
                    $"{label} must contain an RSA private key.",
                    ex);
            }
        }

        return rsa;
    }

    private static void EnsurePublicKeyMatches(RSA privateRsa, RSA publicRsa)
    {
        if (PublicKeysMatch(privateRsa, publicRsa))
            return;

        throw new InvalidOperationException(
            "JWT public key does not match the configured private key.");
    }

    private static bool PublicKeysMatch(RSA first, RSA second)
    {
        var firstParameters = first.ExportParameters(includePrivateParameters: false);
        var secondParameters = second.ExportParameters(includePrivateParameters: false);

        return CryptographicOperations.FixedTimeEquals(
                   firstParameters.Modulus,
                   secondParameters.Modulus)
               && firstParameters.Exponent.AsSpan()
                   .SequenceEqual(secondParameters.Exponent);
    }

    private static string? ResolvePem(
        string? raw,
        string? base64,
        string? path,
        string label)
    {
        if (!string.IsNullOrWhiteSpace(raw))
            return NormalizePem(raw);

        if (!string.IsNullOrWhiteSpace(base64))
        {
            try
            {
                return NormalizePem(
                    Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim())));
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException(
                    $"{label} base64 is invalid.",
                    ex);
            }
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            if (!File.Exists(path))
                throw new InvalidOperationException(
                    $"{label} file '{path}' was not found.");

            return NormalizePem(File.ReadAllText(path));
        }

        return null;
    }

    private static string NormalizePem(string value) =>
        value.Replace("\\n", "\n", StringComparison.Ordinal).Trim();
}

internal sealed class JwtSigningMaterial(
    SigningCredentials signingCredentials,
    TokenValidationParameters validationParameters,
    RSA? privateRsa,
    IReadOnlyList<RSA> publicRsas,
    IReadOnlyList<JwksKey> jwks) : IDisposable
{
    public SigningCredentials SigningCredentials { get; } = signingCredentials;
    public TokenValidationParameters ValidationParameters { get; } = validationParameters;
    public IReadOnlyList<JwksKey> Jwks { get; } = jwks;

    public void Dispose()
    {
        privateRsa?.Dispose();
        foreach (var publicRsa in publicRsas)
            publicRsa.Dispose();
    }
}
