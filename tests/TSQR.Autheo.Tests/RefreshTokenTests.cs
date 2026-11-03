using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class RefreshTokenTests
{
    [Fact]
    public void Rehydrate_PreservesReuseRevocationReason()
    {
        var now = DateTime.UtcNow;
        var token = RefreshToken.Rehydrate(
            new RefreshTokenId(Guid.NewGuid()),
            new UserId(Guid.NewGuid()),
            "token-hash",
            now.AddDays(1),
            now,
            "127.0.0.1",
            now,
            "127.0.0.1",
            "replacement-hash",
            true);

        Assert.True(token.RevokedReasonIsReuse);
        Assert.Equal("replacement-hash", token.ReplacedByTokenHash);
    }

    [Fact]
    public void Revoke_WithoutReuse_LeavesReasonNull()
    {
        var now = DateTime.UtcNow;
        var token = RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            new UserId(Guid.NewGuid()),
            "token-hash",
            now.AddDays(1),
            "127.0.0.1");

        token.Revoke("127.0.0.1");

        Assert.Null(token.RevokedReasonIsReuse);
    }
}
