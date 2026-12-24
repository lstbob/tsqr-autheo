using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TSQR.Autheo.WebApi.Security;

namespace TSQR.Autheo.Tests;

public class ServiceCallerAuthenticatorTests
{
    [Theory]
    [InlineData("gateway-credential", ServiceCaller.Gateway)]
    [InlineData("identity-credential", ServiceCaller.Identity)]
    public void Authenticate_KnownCredential_ReturnsTheCaller(string credential, ServiceCaller expected) =>
        Assert.Equal(expected, Authenticate("gateway-credential", "identity-credential", credential));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("other")]
    [InlineData("Gateway-Credential")]
    public void Authenticate_UnknownCredential_ReturnsNull(string? credential) =>
        Assert.Null(Authenticate("gateway-credential", "identity-credential", credential));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Authenticate_WithoutConfiguredCredentials_ReturnsNull(string? credential) =>
        Assert.Null(Authenticate(string.Empty, string.Empty, credential));

    [Theory]
    [InlineData("same", "same", false)]
    [InlineData("one", "two", true)]
    [InlineData("", "", true)]
    public void Validate_RejectsOneCredentialForTwoServices(string gateway, string identity, bool valid)
    {
        var result = new ServiceCredentialOptionsValidator().Validate(
            null, new ServiceCredentialOptions { Gateway = gateway, Identity = identity });

        Assert.Equal(valid, result.Succeeded);
    }

    private static ServiceCaller? Authenticate(string gateway, string identity, string? credential)
    {
        var context = new DefaultHttpContext();
        if (credential is not null)
            context.Request.Headers[ServiceCallerAuthenticator.HeaderName] = credential;

        return new ServiceCallerAuthenticator(
            Options.Create(new ServiceCredentialOptions { Gateway = gateway, Identity = identity }))
            .Authenticate(context.Request);
    }
}
