using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TSQR.Autheo.WebApi.Security;

namespace TSQR.Autheo.Tests;

public class GatewayCallerAuthenticatorTests
{
    [Fact]
    public void The_gateway_credential_is_accepted() =>
        Assert.True(IsAuthenticated("gateway-credential", "gateway-credential"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("other")]
    [InlineData("Gateway-Credential")]
    public void An_unknown_credential_is_refused(string? credential) =>
        Assert.False(IsAuthenticated("gateway-credential", credential));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Every_caller_is_refused_without_a_configured_credential(string? credential) =>
        Assert.False(IsAuthenticated(string.Empty, credential));

    private static bool IsAuthenticated(string gateway, string? credential)
    {
        var context = new DefaultHttpContext();
        if (credential is not null)
            context.Request.Headers[GatewayCallerAuthenticator.HeaderName] = credential;

        return new GatewayCallerAuthenticator(Options.Create(new ServiceCredentialOptions { Gateway = gateway }))
            .IsAuthenticated(context.Request);
    }
}
