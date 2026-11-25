using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Builds the signing and validation material for autheo access tokens. RSA
/// private-key configuration selects RS256; the legacy symmetric key remains
/// supported for the rollout window.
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
                symmetricKey,
                keyId: null,
                SecurityAlgorithms.HmacSha256),
            privateRsa: null,
            publicRsa: null);
    }

    private static JwtSigningMaterial CreateRsaMaterial(
        JwtOptions options,
        string privatePem)
    {
        var privateRsa = ImportRsa(privatePem, "JWT private key", requirePrivate: true);
        RSA? publicRsa = null;

        try
        {
            var publicPem = ResolvePem(
                options.PublicKey,
                options.PublicKeyBase64,
                options.PublicKeyPath,
                "JWT public key");

            if (publicPem is not null)
            {
                if (publicPem.Contains("PRIVATE KEY", StringComparison.Ordinal))
                    throw new InvalidOperationException(
                        "Jwt:PublicKey must contain a public key, not a private key.");

                publicRsa = ImportRsa(publicPem, "JWT public key", requirePrivate: false);
                EnsurePublicKeyMatches(privateRsa, publicRsa);
            }
            else
            {
                publicRsa = RSA.Create();
                publicRsa.ImportParameters(privateRsa.ExportParameters(includePrivateParameters: false));
            }

            var keyId = string.IsNullOrWhiteSpace(options.KeyId)
                ? JwtOptions.DefaultKeyId
                : options.KeyId;
            var signingKey = new RsaSecurityKey(privateRsa) { KeyId = keyId };
            var validationKey = new RsaSecurityKey(publicRsa) { KeyId = keyId };
            return new JwtSigningMaterial(
                new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256),
                CreateValidationParameters(
                    options,
                    validationKey,
                    keyId,
                    SecurityAlgorithms.RsaSha256),
                privateRsa,
                publicRsa);
        }
        catch
        {
            privateRsa.Dispose();
            publicRsa?.Dispose();
            throw;
        }
    }

    private static TokenValidationParameters CreateValidationParameters(
        JwtOptions options,
        SecurityKey key,
        string? keyId,
        string algorithm)
    {
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = options.Issuer,
            ValidAudience = options.Audience,
            IssuerSigningKey = key,
            ValidAlgorithms = [algorithm],
            ClockSkew = TimeSpan.Zero,
        };

        if (keyId is not null)
        {
            parameters.IssuerSigningKeyResolver = (_, _, kid, _) =>
                string.Equals(kid, keyId, StringComparison.Ordinal)
                    ? [key]
                    : Array.Empty<SecurityKey>();
        }

        return parameters;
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
        var privateParameters = privateRsa.ExportParameters(includePrivateParameters: false);
        var publicParameters = publicRsa.ExportParameters(includePrivateParameters: false);

        if (!CryptographicOperations.FixedTimeEquals(
                privateParameters.Modulus,
                publicParameters.Modulus)
            || !privateParameters.Exponent.AsSpan().SequenceEqual(publicParameters.Exponent))
        {
            throw new InvalidOperationException(
                "JWT public key does not match the configured private key.");
        }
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
    RSA? publicRsa) : IDisposable
{
    public SigningCredentials SigningCredentials { get; } = signingCredentials;
    public TokenValidationParameters ValidationParameters { get; } = validationParameters;

    public void Dispose()
    {
        privateRsa?.Dispose();
        publicRsa?.Dispose();
    }
}
