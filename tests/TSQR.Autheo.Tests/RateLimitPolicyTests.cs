using System.Net;
using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using TSQR.Autheo.WebApi.Controllers;
using TSQR.Autheo.WebApi.RateLimiting;

namespace TSQR.Autheo.Tests;

public sealed class RateLimitPolicyTests
{
    [Fact]
    public void LoginPolicy_AllowsFiveRequestsPerWindow()
    {
        using var limiter = CreateLimiter(c => AuthRateLimitPolicies.LoginPartition(c, new RateLimitingOptions().Login));

        AssertPermitLimit(limiter, expectedPermits: 5);
    }

    [Fact]
    public void ForgotPasswordPolicy_AllowsThreeRequestsPerWindow()
    {
        using var limiter = CreateLimiter(c => AuthRateLimitPolicies.ForgotPasswordPartition(c, new RateLimitingOptions().ForgotPassword));

        AssertPermitLimit(limiter, expectedPermits: 3);
    }

    [Fact]
    public void RegisterPolicy_AllowsFiveRequestsPerWindow()
    {
        using var limiter = CreateLimiter(c => AuthRateLimitPolicies.RegisterPartition(c, new RateLimitingOptions().Register));

        AssertPermitLimit(limiter, expectedPermits: 5);
    }

    [Fact]
    public void Policies_PartitionByClientIp()
    {
        var first = new DefaultHttpContext();
        first.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");
        var second = new DefaultHttpContext();
        second.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.11");

        var firstPartition = AuthRateLimitPolicies.LoginPartition(first, new RateLimitingOptions().Login);
        var secondPartition = AuthRateLimitPolicies.LoginPartition(second, new RateLimitingOptions().Login);

        Assert.NotEqual(firstPartition.PartitionKey, secondPartition.PartitionKey);
    }

    [Theory]
    [InlineData(nameof(AuthController.Register), AuthRateLimitPolicies.Register)]
    [InlineData(nameof(AuthController.Login), AuthRateLimitPolicies.Login)]
    [InlineData(nameof(AuthController.ForgotPassword), AuthRateLimitPolicies.ForgotPassword)]
    public void AuthActions_HaveExpectedRateLimitPolicy(string methodName, string expectedPolicy)
    {
        var method = typeof(AuthController).GetMethod(
            methodName,
            BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(method);
        var attribute = method.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(expectedPolicy, attribute.PolicyName);
    }

    private static RateLimiter CreateLimiter(
        Func<HttpContext, RateLimitPartition<string>> policy)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.10");
        var partition = policy(context);
        return partition.Factory(partition.PartitionKey);
    }

    private static void AssertPermitLimit(RateLimiter limiter, int expectedPermits)
    {
        for (var i = 0; i < expectedPermits; i++)
        {
            using var lease = limiter.AttemptAcquire(1);
            Assert.True(lease.IsAcquired, $"Request {i + 1} should be allowed.");
        }

        using var rejected = limiter.AttemptAcquire(1);
        Assert.False(rejected.IsAcquired);
    }
}
