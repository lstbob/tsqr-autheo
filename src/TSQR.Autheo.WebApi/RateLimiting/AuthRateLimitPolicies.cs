using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TSQR.Autheo.WebApi.RateLimiting;

public static class AuthRateLimitPolicies
{
    public const string Login = "auth-login";
    public const string ForgotPassword = "auth-forgot-password";
    public const string Register = "auth-register";

    public static void Configure(RateLimiterOptions options, RateLimitingOptions limits)
    {
        options.AddPolicy<string>(Login, context => LoginPartition(context, limits.Login));
        options.AddPolicy<string>(ForgotPassword, context => ForgotPasswordPartition(context, limits.ForgotPassword));
        options.AddPolicy<string>(Register, context => RegisterPartition(context, limits.Register));
    }

    public static RateLimitPartition<string> LoginPartition(HttpContext context, FixedWindowLimitOptions limit) =>
        CreatePartition(context, limit.PermitLimit, limit.Window);

    public static RateLimitPartition<string> ForgotPasswordPartition(HttpContext context, FixedWindowLimitOptions limit) =>
        CreatePartition(context, limit.PermitLimit, limit.Window);

    public static RateLimitPartition<string> RegisterPartition(HttpContext context, FixedWindowLimitOptions limit) =>
        CreatePartition(context, limit.PermitLimit, limit.Window);

    private static RateLimitPartition<string> CreatePartition(
        HttpContext context,
        int permitLimit,
        TimeSpan window)
    {
        var partitionKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            });
    }
}
