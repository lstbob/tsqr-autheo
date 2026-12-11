using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Errors;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Tests;

public class IdentityRoleGrantSourceTests
{
    private static readonly User Ana = User.Create(
        new UserId(Guid.NewGuid()), "ana@example.com", "hash", "Ana", RoleName.Regular).Value;

    private static HttpResponseMessage Ok(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    [Fact]
    public async Task SendsGetToGrantsEndpointWithCommunityIdAndInternalKey()
    {
        var handler = new StubHttpMessageHandler(_ => Ok(new { grants = Array.Empty<object>() }));

        await Create(handler).ResolveAsync(Ana, 7);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            $"/internal/users/{Ana.Id.Value}/grants?communityId=7",
            request.RequestUri?.PathAndQuery);
        Assert.Equal("internal-secret", Assert.Single(request.Headers.GetValues("X-Internal-Api-Key")));
    }

    [Fact]
    public async Task OmitsCommunityIdQueryWhenNoActiveCommunity()
    {
        var handler = new StubHttpMessageHandler(_ => Ok(new { grants = Array.Empty<object>() }));

        await Create(handler).ResolveAsync(Ana, null);

        var request = Assert.Single(handler.Requests);
        Assert.Equal($"/internal/users/{Ana.Id.Value}/grants", request.RequestUri?.PathAndQuery);
    }

    [Fact]
    public async Task ReturnsComposedGrantsOnSuccess()
    {
        var handler = new StubHttpMessageHandler(_ => Ok(new
        {
            grants = new object[]
            {
                new { communityId = 7, role = "LocationCoordinator", permissions = new[] { "tools.manage", "platform.x" } },
                new { communityId = 9, role = "Admin", permissions = new[] { "other.perm" } },
                new { communityId = (int?)null, role = "Regular", permissions = new[] { "platform.communities.manage" } },
            },
        }));

        var result = await Create(handler).ResolveAsync(Ana, 7);

        Assert.True(result.IsSuccess);
        Assert.Equal("LocationCoordinator", result.Value.Role);
        Assert.Equal(["platform.communities.manage", "tools.manage"], result.Value.Permissions);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task ReturnsIdentityUnavailableOnErrorStatus(HttpStatusCode status)
    {
        var result = await Create(new StubHttpMessageHandler(_ => new HttpResponseMessage(status)))
            .ResolveAsync(Ana, 7);

        AssertUnavailable(result);
    }

    [Fact]
    public async Task ReturnsIdentityUnavailableOnNotFound()
    {
        var result = await Create(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)))
            .ResolveAsync(Ana, 7);

        AssertUnavailable(result);
    }

    [Fact]
    public async Task ReturnsIdentityUnavailableOnNetworkError()
    {
        var result = await Create(new StubHttpMessageHandler(_ => throw new HttpRequestException("down")))
            .ResolveAsync(Ana, 7);

        AssertUnavailable(result);
    }

    [Fact]
    public async Task ReturnsIdentityUnavailableOnTimeout()
    {
        var result = await Create(new StubHttpMessageHandler(_ => throw new TaskCanceledException("timeout")))
            .ResolveAsync(Ana, 7);

        AssertUnavailable(result);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task ReturnsIdentityUnavailableOnInvalidJson(string body)
    {
        var result = await Create(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        })).ResolveAsync(Ana, 7);

        AssertUnavailable(result);
    }

    [Fact]
    public async Task ReturnsIdentityUnavailableWhenBaseAddressMissing()
    {
        var source = new IdentityRoleGrantSource(
            new HttpClient(new StubHttpMessageHandler(_ => Ok(new { grants = Array.Empty<object>() }))),
            Options.Create(new IdentityServiceOptions { InternalApiKey = "k" }),
            NullLogger<IdentityRoleGrantSource>.Instance);

        AssertUnavailable(await source.ResolveAsync(Ana, 7));
    }

    private static void AssertUnavailable(TSQR.Common.Results.Result<AccessGrants> result)
    {
        Assert.True(result.IsFailure);
        var error = Assert.IsType<DependencyUnavailableError>(result.Error);
        Assert.Equal("identity_unavailable", error.Code);
    }

    private static IdentityRoleGrantSource Create(HttpMessageHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://identity:8080/") },
            Options.Create(new IdentityServiceOptions
            {
                BaseUrl = "http://identity:8080/",
                InternalApiKey = "internal-secret",
            }),
            NullLogger<IdentityRoleGrantSource>.Instance);

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(responder(request));
        }
    }
}
