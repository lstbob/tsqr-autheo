using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Reqnroll;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.E2E.Support;

namespace TSQR.Autheo.E2E.Steps;

[Binding]
public sealed class JwtSigningKeySteps(JwtSigningKeyState state)
{
    private const string RsaRequiredMessage = "requires an RSA private key outside Development";

    [Given("the host environment is {string}")]
    public void GivenTheHostEnvironmentIs(string environment) => state.Environment = environment;

    [Given("only a symmetric signing key of {int} characters is configured")]
    public void GivenOnlyASymmetricSigningKeyIsConfigured(int length)
    {
        var key = new string('k', length);
        state.Settings["Jwt:Key"] = key;
        state.Options.Key = key;
    }

    [Given("the configuration allows the symmetric signing key")]
    public void GivenTheConfigurationAllowsTheSymmetricSigningKey() =>
        state.Settings["Jwt:AllowSymmetricKey"] = "true";

    [Given("symmetric signing is allowed")]
    public void GivenSymmetricSigningIsAllowed() => state.Options.AllowSymmetricKey = true;

    [Given("symmetric signing is not allowed")]
    public void GivenSymmetricSigningIsNotAllowed() => state.Options.AllowSymmetricKey = false;

    [Given("an RSA private key of {int} bits is configured")]
    public void GivenAnRsaPrivateKeyIsConfigured(int bits)
    {
        using var rsa = RSA.Create(bits);
        state.Options.PrivateKey = rsa.ExportPkcs8PrivateKeyPem();
        state.Options.KeyId = "test-kid";
    }

    [When("autheo starts")]
    public void WhenAutheoStarts()
    {
        using var root = new WebApplicationFactory<Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(state.Environment);
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=autheo_startup_test");
            builder.UseSetting("Jwt:PrivateKey", "");
            builder.UseSetting("Jwt:PrivateKeyBase64", "");
            builder.UseSetting("Jwt:PrivateKeyPath", "");
            foreach (var (key, value) in state.Settings)
                builder.UseSetting(key, value);
        });

        state.StartupError = Record.Exception(() =>
        {
            using var client = factory.CreateClient();
        });
    }

    [When("the JWT configuration is validated")]
    public void WhenTheJwtConfigurationIsValidated() =>
        state.ValidationResult = new JwtOptionsValidator().Validate(null, state.Options);

    [When("the token service is created")]
    public void WhenTheTokenServiceIsCreated() =>
        state.CreationError = Record.Exception(
            () => new JwtTokenService(Options.Create(state.Options)));

    [Then("autheo does not start")]
    public void ThenAutheoDoesNotStart() => Assert.NotNull(state.StartupError);

    [Then("autheo starts")]
    public void ThenAutheoStarts() => Assert.Null(state.StartupError);

    [Then("the startup error says that an RSA private key is required outside Development")]
    public void ThenTheStartupErrorSaysThatAnRsaPrivateKeyIsRequired()
    {
        Assert.NotNull(state.StartupError);
        Assert.Contains(RsaRequiredMessage, state.StartupError.ToString());
    }

    [Then("the JWT configuration is valid")]
    public void ThenTheJwtConfigurationIsValid()
    {
        Assert.NotNull(state.ValidationResult);
        Assert.True(state.ValidationResult.Succeeded, state.ValidationResult.FailureMessage);
    }

    [Then("the JWT configuration is not valid")]
    public void ThenTheJwtConfigurationIsNotValid()
    {
        Assert.NotNull(state.ValidationResult);
        Assert.True(state.ValidationResult.Failed);
    }

    [Then("the error says that an RSA private key is required outside Development")]
    public void ThenTheErrorSaysThatAnRsaPrivateKeyIsRequired()
    {
        Assert.NotNull(state.ValidationResult);
        Assert.Contains(RsaRequiredMessage, state.ValidationResult.FailureMessage);
    }

    [Then("the token service is not created")]
    public void ThenTheTokenServiceIsNotCreated()
    {
        var error = Assert.IsType<InvalidOperationException>(state.CreationError);
        Assert.Contains(RsaRequiredMessage, error.Message);
    }
}
