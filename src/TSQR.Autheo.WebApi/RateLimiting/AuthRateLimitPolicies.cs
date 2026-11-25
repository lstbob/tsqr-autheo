using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TSQR.Autheo.WebApi.RateLimiting;

public static class AuthRateLimitPolicies
{
    public const string Login = "auth-login";
    public const string ForgotPassword = "auth-forgot-password";
    public const string Register = "auth-register";

    public static void Configure(RateLimiterOptions options)
    {
        options.AddPolicy(Login, LoginPartition);
        options.AddPolicy(ForgotPassword, ForgotPasswordPartition);
        options.AddPolicy(Register, RegisterPartition);
    }

    public static RateLimitPartition<string> LoginPartition(HttpContext context) =>
        CreatePartition(context, permitLimit: 5, window: TimeSpan.FromMinutes(1));

    public static RateLimitPartition<string> ForgotPasswordPartition(HttpContext context) =>
        CreatePartition(context, permitLimit: 3, window: TimeSpan.FromMinutes(1));

    public static RateLimitPartition<string> RegisterPartition(HttpContext context) =>
        CreatePartition(context, permitLimit: 5, window: TimeSpan.FromHours(1));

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
