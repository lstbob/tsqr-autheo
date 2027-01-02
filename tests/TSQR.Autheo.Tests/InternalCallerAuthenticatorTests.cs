using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TSQR.Autheo.WebApi.Security;

namespace TSQR.Autheo.Tests;

public class InternalCallerAuthenticatorTests
{
    private const string Key = "internal-api-key-value";

    [Fact]
    public void The_listing_returns_only_to_a_caller_with_the_configured_key() =>
        Assert.True(IsAuthenticated(Key, Key));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-key")]
    [InlineData("Internal-Api-Key-Value")]
    [InlineData("internal-api-key-value-and-more")]
    [InlineData("internal")]
    public void A_call_without_a_valid_key_is_rejected(string? header) =>
        Assert.False(IsAuthenticated(Key, header));

    [Fact]
    public void A_call_with_only_the_gateway_service_credential_is_rejected()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[GatewayCallerAuthenticator.HeaderName] = Key;

        var authenticator = new InternalCallerAuthenticator(Options.Create(new InternalApiOptions { Key = Key }));

        Assert.False(authenticator.IsAuthenticated(context.Request));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("any-other-key")]
    public void A_service_with_no_configured_key_rejects_every_call(string? header) =>
        Assert.False(IsAuthenticated(string.Empty, header));

    [Fact]
    public void The_key_is_read_from_the_X_Internal_Api_Key_header() =>
        Assert.Equal("X-Internal-Api-Key", InternalCallerAuthenticator.HeaderName);

    private static bool IsAuthenticated(string configured, string? header)
    {
        var context = new DefaultHttpContext();
        if (header is not null)
            context.Request.Headers[InternalCallerAuthenticator.HeaderName] = header;

        return new InternalCallerAuthenticator(Options.Create(new InternalApiOptions { Key = configured }))
            .IsAuthenticated(context.Request);
    }
}
