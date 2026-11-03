using System.Security.Cryptography;
using System.Text;

namespace TSQR.Autheo.Application.Services;

/// <summary>
/// Generates and hashes the opaque password-reset secret. Only the hash is
/// persisted; the raw value is delivered out of band.
/// </summary>
public static class PasswordResetTokenSecret
{
    public static string Create() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
