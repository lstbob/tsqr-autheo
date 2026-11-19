using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Tests;

public class CommunityResolverTests
{
    [Fact]
    public async Task ResolveCommunityIdAsync_SendsSubjectAndInternalKey()
    {
        var userId = Guid.NewGuid();
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { communityId = 7 }),
        });
        var resolver = CreateResolver(handler);

        var communityId = await resolver.ResolveCommunityIdAsync(userId);

        Assert.Equal(7, communityId);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(
            $"/internal/members/community?subject={userId}",
            request.RequestUri?.PathAndQuery);
        Assert.Equal(
            "internal-secret",
            Assert.Single(request.Headers.GetValues("X-Internal-Api-Key")));
    }

    [Fact]
    public async Task ResolveCommunityIdAsync_ReturnsNullWhenSubjectIsNotLinked()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var resolver = CreateResolver(handler);

        var communityId = await resolver.ResolveCommunityIdAsync(Guid.NewGuid());

        Assert.Null(communityId);
    }

    [Fact]
    public async Task ResolveCommunityIdAsync_ReturnsNullWhenToolLibraryIsUnavailable()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("down"));
        var resolver = CreateResolver(handler);

        var communityId = await resolver.ResolveCommunityIdAsync(Guid.NewGuid());

        Assert.Null(communityId);
    }

    private static ToolLibraryCommunityResolver CreateResolver(HttpMessageHandler handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("http://tool-lib:8080/") },
            Options.Create(new ToolLibraryOptions
            {
                BaseUrl = "http://tool-lib:8080/",
                InternalApiKey = "internal-secret",
            }));

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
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
