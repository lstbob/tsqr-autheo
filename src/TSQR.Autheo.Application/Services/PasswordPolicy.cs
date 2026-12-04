using TSQR.Common.Errors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Services;

public static class PasswordPolicy
{
    public const int MinimumLength = 12;
    public const int MaximumLength = 128;

    private static readonly HashSet<string> BlockList = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012", "1234567890123", "111111111111", "000000000000",
        "123123123123", "password1234", "password123!", "passwordpassword",
        "qwerty123456", "qwertyuiop12", "iloveyou1234", "letmein12345",
        "welcome12345", "changeme1234", "administrator", "townsquare123",
    };

    public static Result Validate(string? password, string field)
    {
        if (password is null || password.Length < MinimumLength)
            return new ValidationError(field, "Password must be at least 12 characters.");
        if (password.Length > MaximumLength)
            return new ValidationError(field, "Password must be at most 128 characters.");
        if (BlockList.Contains(password.Trim()))
            return new ValidationError(field, "Password is too common. Choose a different password.");
        return Result.Success();
    }
}
