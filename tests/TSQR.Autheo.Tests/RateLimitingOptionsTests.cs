using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TSQR.Autheo.WebApi.RateLimiting;

namespace TSQR.Autheo.Tests;

public sealed class RateLimitingOptionsTests
{
    [Fact]
    public void Login_limit_defaults_to_5_per_60_seconds()
    {
        var options = Bind();

        Assert.Equal(5, options.Login.PermitLimit);
        Assert.Equal(60, options.Login.WindowSeconds);
        AssertLimiter(Limiter(c => AuthRateLimitPolicies.LoginPartition(c, options.Login), "203.0.113.10"), 5);
    }

    [Fact]
    public void Forgot_password_limit_defaults_to_3_per_60_seconds()
    {
        var options = Bind();

        Assert.Equal(3, options.ForgotPassword.PermitLimit);
        Assert.Equal(60, options.ForgotPassword.WindowSeconds);
        AssertLimiter(Limiter(c => AuthRateLimitPolicies.ForgotPasswordPartition(c, options.ForgotPassword), "203.0.113.10"), 3);
    }

    [Fact]
    public void Register_limit_defaults_to_5_per_3600_seconds()
    {
        var options = Bind();

        Assert.Equal(5, options.Register.PermitLimit);
        Assert.Equal(3600, options.Register.WindowSeconds);
        AssertLimiter(Limiter(c => AuthRateLimitPolicies.RegisterPartition(c, options.Register), "203.0.113.10"), 5);
    }

    [Theory]
    [InlineData("Login", 50, 30)]
    [InlineData("ForgotPassword", 20, 10)]
    [InlineData("Register", 100, 600)]
    public void Configured_values_replace_the_defaults(string policy, int limit, int window)
    {
        var options = Bind(
            ($"RateLimiting:{policy}:PermitLimit", limit.ToString()),
            ($"RateLimiting:{policy}:WindowSeconds", window.ToString()));

        var (permit, seconds, partition) = policy switch
        {
            "Login" => (options.Login.PermitLimit, options.Login.WindowSeconds,
                (Func<HttpContext, RateLimitPartition<string>>)(c => AuthRateLimitPolicies.LoginPartition(c, options.Login))),
            "ForgotPassword" => (options.ForgotPassword.PermitLimit, options.ForgotPassword.WindowSeconds,
                c => AuthRateLimitPolicies.ForgotPasswordPartition(c, options.ForgotPassword)),
            _ => (options.Register.PermitLimit, options.Register.WindowSeconds,
                c => AuthRateLimitPolicies.RegisterPartition(c, options.Register)),
        };

        Assert.Equal(limit, permit);
        Assert.Equal(window, seconds);
        AssertLimiter(Limiter(partition, "203.0.113.10"), limit);
    }

    [Theory]
    [InlineData("RateLimiting:Login:PermitLimit", "0")]
    [InlineData("RateLimiting:Login:WindowSeconds", "0")]
    [InlineData("RateLimiting:ForgotPassword:PermitLimit", "0")]
    [InlineData("RateLimiting:ForgotPassword:WindowSeconds", "0")]
    [InlineData("RateLimiting:Register:PermitLimit", "0")]
    [InlineData("RateLimiting:Register:WindowSeconds", "-1")]
    [InlineData("RateLimiting:Login:PermitLimit", "-5")]
    public void Validator_rejects_values_not_greater_than_zero_and_names_the_key(string key, string value)
    {
        var options = Bind((key, value));

        var result = new RateLimitingOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(key, string.Join(" ", result.Failures!));
    }

    [Fact]
    public void Validator_accepts_defaults()
    {
        var result = new RateLimitingOptionsValidator().Validate(null, Bind());

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Two_client_addresses_have_separate_limits()
    {
        var options = Bind(("RateLimiting:Login:PermitLimit", "2"));
        var first = Context("203.0.113.10");
        var second = Context("203.0.113.11");
        var firstPartition = AuthRateLimitPolicies.LoginPartition(first, options.Login);
        var secondPartition = AuthRateLimitPolicies.LoginPartition(second, options.Login);

        Assert.NotEqual(firstPartition.PartitionKey, secondPartition.PartitionKey);

        using var firstLimiter = firstPartition.Factory(firstPartition.PartitionKey);
        using var secondLimiter = secondPartition.Factory(secondPartition.PartitionKey);
        using (var a = firstLimiter.AttemptAcquire(1)) Assert.True(a.IsAcquired);
        using (var b = firstLimiter.AttemptAcquire(1)) Assert.True(b.IsAcquired);
        using (var c = firstLimiter.AttemptAcquire(1)) Assert.False(c.IsAcquired);
        using (var d = secondLimiter.AttemptAcquire(1)) Assert.True(d.IsAcquired);
    }

    [Fact]
    public void Partition_key_falls_back_to_unknown_without_client_address()
    {
        var partition = AuthRateLimitPolicies.LoginPartition(new DefaultHttpContext(), new RateLimitingOptions().Login);

        Assert.Equal("unknown", partition.PartitionKey);
    }

    [Theory]
    [InlineData("Login", "/api/auth/login", 2)]
    [InlineData("ForgotPassword", "/api/auth/forgot-password", 1)]
    [InlineData("Register", "/api/auth/register", 3)]
    public async Task Configured_limits_reach_the_registered_policies(string policy, string path, int limit)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=autheo_startup_test");
            builder.UseSetting("Jwt:Key", "startup-test-symmetric-key-0123456789abc");
            builder.UseSetting($"RateLimiting:{policy}:PermitLimit", limit.ToString());
            builder.UseSetting($"RateLimiting:{policy}:WindowSeconds", "600");
        });
        using var client = factory.CreateClient();

        for (var i = 0; i < limit; i++)
        {
            using var allowed = await client.PostAsync(path, new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        using var rejected = await client.PostAsync(path, new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
        Assert.NotEqual(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    private static RateLimitingOptions Bind(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();
        return configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>()
            ?? new RateLimitingOptions();
    }

    private static DefaultHttpContext Context(string ip)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        return context;
    }

    private static RateLimiter Limiter(Func<HttpContext, RateLimitPartition<string>> policy, string ip)
    {
        var partition = policy(Context(ip));
        return partition.Factory(partition.PartitionKey);
    }

    private static void AssertLimiter(RateLimiter limiter, int permits)
    {
        using (limiter)
        {
            for (var i = 0; i < permits; i++)
            {
                using var lease = limiter.AttemptAcquire(1);
                Assert.True(lease.IsAcquired, $"Request {i + 1} should be allowed.");
            }

            using var rejected = limiter.AttemptAcquire(1);
            Assert.False(rejected.IsAcquired);
        }
    }
}
