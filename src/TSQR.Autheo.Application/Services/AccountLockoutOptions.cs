using Microsoft.Extensions.Options;

namespace TSQR.Autheo.Application.Services;

public sealed class AccountLockoutOptions
{
    public const string SectionName = "AccountLockout";

    public int MaxFailedAttempts { get; init; } = 5;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan LockoutDuration { get; init; } = TimeSpan.FromMinutes(15);
}

public sealed class AccountLockoutOptionsValidator : IValidateOptions<AccountLockoutOptions>
{
    public ValidateOptionsResult Validate(string? name, AccountLockoutOptions options)
    {
        var failures = new List<string>();
        if (options.MaxFailedAttempts < 1)
            failures.Add($"{AccountLockoutOptions.SectionName}:{nameof(options.MaxFailedAttempts)} must be at least 1.");
        if (options.FailureWindow <= TimeSpan.Zero)
            failures.Add($"{AccountLockoutOptions.SectionName}:{nameof(options.FailureWindow)} must be greater than zero.");
        if (options.LockoutDuration <= TimeSpan.Zero)
            failures.Add($"{AccountLockoutOptions.SectionName}:{nameof(options.LockoutDuration)} must be greater than zero.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
