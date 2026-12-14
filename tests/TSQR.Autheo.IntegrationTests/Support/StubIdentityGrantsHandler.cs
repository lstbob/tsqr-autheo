using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

namespace TSQR.Autheo.IntegrationTests;

public sealed record StubGrant(int? CommunityId, string Role, string[] Permissions);

public sealed class StubIdentityGrantsHandler : HttpMessageHandler
{
    private readonly ConcurrentDictionary<(string Sub, int? CommunityId), StubGrant[]> _responses = new();

    public bool Fail { get; set; }
    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

    public void Set(Guid sub, int? communityId, params StubGrant[] grants) =>
        _responses[(sub.ToString(), communityId)] = grants;

    public void Reset()
    {
        _responses.Clear();
        Fail = false;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        if (Fail)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var segments = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
        var sub = segments[^2];
        int? community = null;
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
        if (int.TryParse(query["communityId"], out var parsed))
            community = parsed;

        var grants = _responses.TryGetValue((sub, community), out var found) ? found : [];
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                grants = grants.Select(g => new { communityId = g.CommunityId, role = g.Role, permissions = g.Permissions }),
            }),
        });
    }
}
