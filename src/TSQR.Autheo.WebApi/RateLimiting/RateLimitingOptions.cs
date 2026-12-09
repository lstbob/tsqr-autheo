namespace TSQR.Autheo.WebApi.RateLimiting;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public FixedWindowLimitOptions Login { get; set; } = new() { PermitLimit = 5, WindowSeconds = 60 };

    public FixedWindowLimitOptions ForgotPassword { get; set; } = new() { PermitLimit = 3, WindowSeconds = 60 };

    public FixedWindowLimitOptions Register { get; set; } = new() { PermitLimit = 5, WindowSeconds = 3600 };
}

public sealed class FixedWindowLimitOptions
{
    public int PermitLimit { get; set; }

    public int WindowSeconds { get; set; }

    public TimeSpan Window => TimeSpan.FromSeconds(WindowSeconds);
}
