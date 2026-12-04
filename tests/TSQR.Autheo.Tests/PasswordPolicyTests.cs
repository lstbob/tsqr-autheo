using TSQR.Autheo.Application.Services;
using TSQR.Common.Errors;

namespace TSQR.Autheo.Tests;

public class PasswordPolicyTests
{
    [Fact]
    public void Rejects_ElevenCharacters()
    {
        var result = PasswordPolicy.Validate(new string('a', 11), "Password");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Password", error.Code);
        Assert.Equal("Password must be at least 12 characters.", error.Message);
    }

    [Fact]
    public void Accepts_TwelveCharacters()
    {
        Assert.True(PasswordPolicy.Validate("Tw3lve-Chars", "Password").IsSuccess);
    }

    [Fact]
    public void Accepts_128Characters()
    {
        Assert.True(PasswordPolicy.Validate(new string('a', 128), "Password").IsSuccess);
    }

    [Fact]
    public void Rejects_MoreThan128Characters()
    {
        var result = PasswordPolicy.Validate(new string('a', 129), "NewPassword");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("NewPassword", error.Code);
        Assert.Equal("Password must be at most 128 characters.", error.Message);
    }

    [Fact]
    public void Rejects_Null()
    {
        var result = PasswordPolicy.Validate(null, "Password");

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void Rejects_BlockListEntry_IgnoringCase()
    {
        var result = PasswordPolicy.Validate("Password1234", "Password");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("Password is too common. Choose a different password.", error.Message);
    }
}
