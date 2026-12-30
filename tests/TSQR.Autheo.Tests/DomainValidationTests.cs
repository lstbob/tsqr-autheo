using TSQR.Autheo.Domain;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class DomainValidationTests
{
    [Theory]
    [InlineData("", "password-hash", "Test User")]
    [InlineData("not-an-email", "password-hash", "Test User")]
    [InlineData("user@example.com", "", "Test User")]
    [InlineData("user@example.com", "password-hash", "")]
    public void User_Create_InvalidInput_ReturnsValidationWithoutThrowing(
        string email,
        string passwordHash,
        string fullName)
    {
        var result = User.Create(
            new UserId(Guid.NewGuid()),
            email,
            passwordHash,
            fullName,
            RoleName.Regular);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void User_ChangePassword_BlankHash_ReturnsValidationAndLeavesHashUnchanged()
    {
        var user = NewUser();

        var result = user.ChangePassword(" ");

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("password-hash", user.PasswordHash);
    }

    [Fact]
    public void User_Rehydrate_PreservesAuditFields()
    {
        var createdAt = DateTime.UtcNow.AddDays(-10);
        var updatedAt = DateTime.UtcNow.AddDays(-1);
        var lastLoginAt = DateTime.UtcNow.AddHours(-2);

        var user = User.Rehydrate(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular,
            true,
            true,
            createdAt,
            updatedAt,
            lastLoginAt,
            42);

        Assert.Equal(createdAt, user.CreatedAt);
        Assert.Equal(updatedAt, user.UpdatedAt);
        Assert.Equal(lastLoginAt, user.LastLoginAt);
        Assert.Equal(42, user.RowVersion);
    }

    [Fact]
    public void RefreshToken_Create_BlankHash_ReturnsValidation()
    {
        var result = RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            new UserId(Guid.NewGuid()),
            " ",
            DateTime.UtcNow.AddDays(1),
            "127.0.0.1");

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void RefreshToken_Rotate_RevokedToken_ReturnsValidation()
    {
        var token = NewRefreshToken();
        token.Revoke("127.0.0.1");

        var result = token.Rotate("new-hash", DateTime.UtcNow.AddDays(7), "127.0.0.1");

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.Null(token.ReplacedByTokenHash);
    }

    [Fact]
    public void RefreshToken_Rotate_BlankReplacementHash_ReturnsValidationAndKeepsParentActive()
    {
        var token = NewRefreshToken();

        var result = token.Rotate(" ", DateTime.UtcNow.AddDays(7), "127.0.0.1");

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
        Assert.True(token.IsActive);
        Assert.Null(token.ReplacedByTokenHash);
    }

    [Fact]
    public void PasswordResetToken_Verify_ExpiredToken_ReturnsValidation()
    {
        var token = PasswordResetToken.Create(
            Guid.NewGuid(),
            "token-hash",
            DateTime.UtcNow.AddMinutes(-1));

        var result = token.Verify(DateTime.UtcNow);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void PasswordResetToken_Verify_UsedToken_ReturnsValidation()
    {
        var token = PasswordResetToken.Create(
            Guid.NewGuid(),
            "token-hash",
            DateTime.UtcNow.AddHours(1));
        token.MarkAsUsed();

        var result = token.Verify(DateTime.UtcNow);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void PasswordResetToken_Verify_ValidToken_Succeeds()
    {
        var token = PasswordResetToken.Create(
            Guid.NewGuid(),
            "token-hash",
            DateTime.UtcNow.AddHours(1));

        Assert.True(token.Verify(DateTime.UtcNow).IsSuccess);
    }

    private static User NewUser() =>
        User.Create(
            new UserId(Guid.NewGuid()),
            "user@example.com",
            "password-hash",
            "Test User",
            RoleName.Regular).Value;

    private static RefreshToken NewRefreshToken() =>
        RefreshToken.Create(
            new RefreshTokenId(Guid.NewGuid()),
            new UserId(Guid.NewGuid()),
            "token-hash",
            DateTime.UtcNow.AddDays(1),
            "127.0.0.1").Value;
}
