using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Infrastructure.Services;

namespace TSQR.Autheo.Tests;

public class OptionsStartupTests
{
    private static readonly (string PrivateKey, string PublicKey) Keys = CreateKeys();

    [Theory]
    [InlineData("")]
    [InlineData("/internal")]
    [InlineData("ftp://identity.test")]
    public void Host_does_not_start_when_role_grants_have_no_http_base_url(string baseUrl) =>
        AssertStartFails(
            "Identity:BaseUrl",
            "Development",
            ("Identity:UseRoleGrants", "true"),
            ("Identity:BaseUrl", baseUrl));

    [Theory]
    [InlineData("AccountLockout:MaxFailedAttempts", "0")]
    [InlineData("AccountLockout:FailureWindow", "00:00:00")]
    [InlineData("AccountLockout:LockoutDuration", "-00:01:00")]
    public void Host_does_not_start_when_a_lockout_value_is_not_positive(string key, string value) =>
        AssertStartFails(key, "Development", (key, value));

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void Host_does_not_start_when_the_backfill_batch_size_is_not_positive(string batchSize) =>
        AssertStartFails(
            "AccountConfirmedBackfill:BatchSize",
            "Development",
            ("AccountConfirmedBackfill:BatchSize", batchSize));

    [Theory]
    [InlineData("Email:PasswordResetUrl", "/reset-password")]
    [InlineData("Email:SmtpPort", "0")]
    [InlineData("Email:SmtpPort", "65536")]
    [InlineData("Email:FromAddress", "not-an-address")]
    public void Host_does_not_start_when_an_smtp_setting_is_not_valid(string key, string value) =>
        AssertStartFails(key, "Development", ("Email:SmtpHost", "mail.test"), (key, value));

    [Fact]
    public void Host_does_not_start_when_the_reset_token_is_logged_in_production() =>
        AssertStartFails("Email:LogResetToken", "Production", ("Email:LogResetToken", "true"));

    [Theory]
    [InlineData("Production", "false")]
    [InlineData("Development", "true")]
    public void Host_starts_when_token_logging_fits_the_environment(string environment, string logResetToken)
    {
        using var factory = CreateFactory(environment, ("Email:LogResetToken", logResetToken));

        using var client = factory.CreateClient();

        Assert.NotNull(client);
    }

    [Fact]
    public void Role_grants_options_are_bound_from_the_identity_section()
    {
        using var factory = CreateFactory(
            "Development",
            ("Identity:UseRoleGrants", "true"),
            ("Identity:BaseUrl", "http://identity.test/"));

        var options = factory.Services.GetRequiredService<IOptions<IdentityServiceOptions>>().Value;

        Assert.True(options.UseRoleGrants);
        Assert.Equal("http://identity.test/", options.BaseUrl);
        Assert.IsType<IdentityRoleGrantSource>(factory.Services.GetRequiredService<IRoleGrantSource>());
    }

    [Theory]
    [InlineData("", typeof(LoggingEmailSender))]
    [InlineData("mail.test", typeof(SmtpEmailSender))]
    public void The_smtp_host_selects_the_email_sender(string smtpHost, Type expected)
    {
        using var factory = CreateFactory("Development", ("Email:SmtpHost", smtpHost));
        using var scope = factory.Services.CreateScope();

        Assert.IsType(expected, scope.ServiceProvider.GetRequiredService<IEmailSender>());
    }

    private static void AssertStartFails(
        string expectedKey, string environment, params (string Key, string Value)[] settings)
    {
        using var factory = CreateFactory(environment, settings);

        var exception = Record.Exception(() => factory.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains(nameof(OptionsValidationException), exception.ToString());
        Assert.Contains(expectedKey, exception.ToString());
    }

    private static WebApplicationFactory<Program> CreateFactory(
        string environment, params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=autheo_startup_test");
            builder.UseSetting("Jwt:Key", "");
            builder.UseSetting("Jwt:PrivateKey", Keys.PrivateKey);
            builder.UseSetting("Jwt:PrivateKeyBase64", "");
            builder.UseSetting("Jwt:PrivateKeyPath", "");
            builder.UseSetting("Jwt:PublicKey", Keys.PublicKey);
            builder.UseSetting("Jwt:PublicKeyBase64", "");
            builder.UseSetting("Jwt:PublicKeyPath", "");
            builder.UseSetting("Jwt:PublicKeys", "");
            builder.UseSetting("ServiceCredentials:Gateway", "gateway-startup-test-credential-0123456789");
            builder.UseSetting("ServiceCredentials:Identity", "identity-startup-test-credential-0123456789");
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        });

    private static (string PrivateKey, string PublicKey) CreateKeys()
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }
}
