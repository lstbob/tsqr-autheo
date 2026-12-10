using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Services;

public static class PasswordPolicy
{
    public const int MinimumLength = 12;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password1234", "password12345", "123456789012", "1234567890123",
        "qwerty123456", "qwertyuiop12", "iloveyou1234", "welcome12345",
        "letmein12345", "adminadmin12", "passwordpassword", "111111111111",
        "000000000000", "abc123456789", "changeme1234",
    };

    public static Result Validate(string? password, string field)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumLength)
            return new ValidationError(field, $"Password must be at least {MinimumLength} characters.");
        if (Common.Contains(password))
            return new ValidationError(field, "This password is too common. Choose a different password.");
        return Result.Success();
    }
}
