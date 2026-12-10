using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Tests;

public class PasswordHasherTests
{
    [Fact]
    public void Hash_UsesSixHundredThousandIterations()
    {
        var hash = new Pbkdf2PasswordHasher().Hash("Correct-Horse-42");

        Assert.StartsWith("600000.", hash);
        Assert.Equal(3, hash.Split('.').Length);
    }

    [Fact]
    public void NeedsRehash_IsTrueForLowerIterationCount()
    {
        var legacy = new Pbkdf2PasswordHasher(100_000).Hash("Correct-Horse-42");

        Assert.True(new Pbkdf2PasswordHasher().NeedsRehash(legacy));
        Assert.True(new Pbkdf2PasswordHasher().NeedsRehash("not-a-hash"));
    }

    [Fact]
    public void NeedsRehash_IsFalseForCurrentIterationCount()
    {
        var hasher = new Pbkdf2PasswordHasher();

        Assert.False(hasher.NeedsRehash(hasher.Hash("Correct-Horse-42")));
    }

    [Fact]
    public void Verify_AcceptsLegacyHundredThousandIterationHash()
    {
        var legacy = new Pbkdf2PasswordHasher(100_000).Hash("Correct-Horse-42");
        var hasher = new Pbkdf2PasswordHasher();

        Assert.True(hasher.Verify("Correct-Horse-42", legacy));
        Assert.False(hasher.Verify("Wrong-Horse-4242", legacy));
    }

    [Fact]
    public void DummyHash_UsesCurrentIterationsAndRejectsAnyPassword()
    {
        var hasher = new Pbkdf2PasswordHasher();

        Assert.StartsWith("600000.", hasher.DummyHash);
        Assert.Same(hasher.DummyHash, hasher.DummyHash);
        Assert.False(hasher.Verify("Correct-Horse-42", hasher.DummyHash));
        Assert.False(hasher.NeedsRehash(hasher.DummyHash));
    }
}
