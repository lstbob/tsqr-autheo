using System.Security.Cryptography;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Tests;

public class PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void Hash_UsesSixHundredThousandIterations()
    {
        var hash = _hasher.Hash("Correct-Horse-1");

        Assert.StartsWith("600000.", hash);
        Assert.True(_hasher.Verify("Correct-Horse-1", hash));
    }

    [Fact]
    public void Verify_AcceptsLegacyHundredThousandIterationHash()
    {
        var legacy = LegacyHash("Legacy-Passw0rd");

        Assert.True(_hasher.Verify("Legacy-Passw0rd", legacy));
        Assert.False(_hasher.Verify("Other-Passw0rd", legacy));
    }

    [Fact]
    public void NeedsRehash_TrueForLegacyHash_FalseForCurrentHash()
    {
        Assert.True(_hasher.NeedsRehash(LegacyHash("Legacy-Passw0rd")));
        Assert.False(_hasher.NeedsRehash(_hasher.Hash("Legacy-Passw0rd")));
    }

    [Fact]
    public void DummyHash_UsesCurrentIterations_AndMatchesNoPassword()
    {
        Assert.StartsWith("600000.", _hasher.DummyHash);
        Assert.False(_hasher.Verify("any-password-123", _hasher.DummyHash));
    }

    private static string LegacyHash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = KeyDerivation.Pbkdf2(password, salt, KeyDerivationPrf.HMACSHA256, 100_000, 32);
        return $"100000.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }
}
