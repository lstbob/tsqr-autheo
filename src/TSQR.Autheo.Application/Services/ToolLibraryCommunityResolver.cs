using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace TSQR.Autheo.Application.Services;

public sealed class ToolLibraryCommunityResolver(
    HttpClient httpClient,
    IOptions<ToolLibraryOptions> options) : ICommunityResolver
{
    private const string InternalApiKeyHeader = "X-Internal-Api-Key";
    private readonly ToolLibraryOptions _options = options.Value;

    public async Task<int?> ResolveCommunityIdAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        if (httpClient.BaseAddress is null)
            return null;

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"internal/members/community?subject={Uri.EscapeDataString(userId.ToString())}");

            if (!string.IsNullOrWhiteSpace(_options.InternalApiKey))
                request.Headers.Add(InternalApiKeyHeader, _options.InternalApiKey);

            using var response = await httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var payload = await response.Content.ReadFromJsonAsync<CommunityResponse>(ct);
            return payload is { CommunityId: > 0 } ? payload.CommunityId : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // A slow/unavailable lookup must not turn a valid login into a
            // failure. The user can refresh once the dependency recovers.
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record CommunityResponse(int CommunityId);
}
