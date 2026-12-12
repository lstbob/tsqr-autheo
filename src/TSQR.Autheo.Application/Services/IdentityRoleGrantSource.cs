using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TSQR.Autheo.Application.Errors;
using TSQR.Autheo.Domain;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Services;

public sealed class IdentityRoleGrantSource(
    HttpClient httpClient,
    IOptions<IdentityServiceOptions> options,
    ILogger<IdentityRoleGrantSource> logger) : IRoleGrantSource
{
    private const string InternalApiKeyHeader = "X-Internal-Api-Key";
    private readonly IdentityServiceOptions _options = options.Value;

    public async Task<Result<AccessGrants>> ResolveAsync(
        User user,
        int? communityId,
        CancellationToken ct = default)
    {
        if (httpClient.BaseAddress is null)
        {
            logger.LogWarning("Identity base URL is not configured.");
            return Unavailable();
        }

        var path = $"internal/users/{Uri.EscapeDataString(user.Id.Value.ToString())}/grants";
        if (communityId is > 0)
            path += $"?communityId={communityId.Value.ToString(CultureInfo.InvariantCulture)}";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            if (!string.IsNullOrWhiteSpace(_options.InternalApiKey))
                request.Headers.Add(InternalApiKeyHeader, _options.InternalApiKey);

            using var response = await httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Identity grants call failed with status {Status}.", (int)response.StatusCode);
                return Unavailable();
            }

            var payload = await response.Content.ReadFromJsonAsync<GrantsResponse>(ct);
            if (payload?.Grants is null || payload.Grants.Any(grant => grant is null))
            {
                logger.LogWarning("Identity grants response has no grants or a null grant.");
                return Unavailable();
            }

            return AccessGrants.Compose(payload.Grants.OfType<RoleGrant>(), communityId);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Identity grants call timed out.");
            return Unavailable();
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Identity grants call failed with status {Status}.", ex.StatusCode);
            return Unavailable();
        }
        catch (JsonException)
        {
            logger.LogWarning("Identity grants response is not valid JSON.");
            return Unavailable();
        }
        catch (InvalidOperationException)
        {
            logger.LogWarning("Identity grants response content cannot be read.");
            return Unavailable();
        }
    }

    private static DependencyUnavailableError Unavailable() =>
        new("identity_unavailable", "Access grants are unavailable. Try again later.");

    private sealed record GrantsResponse(IReadOnlyList<RoleGrant?>? Grants);
}
