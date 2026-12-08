using Microsoft.Extensions.Options;

namespace TSQR.Autheo.WebApi.RateLimiting;

public sealed class RateLimitingOptionsValidator : IValidateOptions<RateLimitingOptions>
{
    public ValidateOptionsResult Validate(string? name, RateLimitingOptions options)
    {
        var failures = new List<string>();
        Check(failures, nameof(RateLimitingOptions.Login), options.Login);
        Check(failures, nameof(RateLimitingOptions.ForgotPassword), options.ForgotPassword);
        Check(failures, nameof(RateLimitingOptions.Register), options.Register);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void Check(List<string> failures, string policy, FixedWindowLimitOptions limit)
    {
        var prefix = $"{RateLimitingOptions.SectionName}:{policy}";
        if (limit.PermitLimit <= 0)
            failures.Add($"{prefix}:{nameof(limit.PermitLimit)} must be greater than zero.");
        if (limit.WindowSeconds <= 0)
            failures.Add($"{prefix}:{nameof(limit.WindowSeconds)} must be greater than zero.");
    }
}
