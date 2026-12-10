using TSQR.Autheo.Application.Services;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class PasswordPolicyTests
{
    private const string TooShort = "Password must be at least 12 characters.";
    private const string TooCommon = "This password is too common. Choose a different password.";

    [Fact]
    public void Rejects_PasswordShorterThanTwelveCharacters()
    {
        var result = PasswordPolicy.Validate("Abcdefgh-12", "Password");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(TooShort, error.Message);
    }

    [Fact]
    public void Accepts_TwelveCharacterPassword()
    {
        Assert.True(PasswordPolicy.Validate("Abcdefgh-123", "Password").IsSuccess);
    }

    [Theory]
    [InlineData("password1234")]
    [InlineData("PASSWORD1234")]
    [InlineData("PassWord1234")]
    [InlineData("QwertyUiop12")]
    public void Rejects_BlockListedPassword_IgnoringCase(string password)
    {
        var result = PasswordPolicy.Validate(password, "NewPassword");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(TooCommon, error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("               ")]
    public void Rejects_NullOrWhitespace(string? password)
    {
        var result = PasswordPolicy.Validate(password, "Password");

        Assert.True(result.IsFailure);
        Assert.Equal(TooShort, result.Error.Message);
    }
}
