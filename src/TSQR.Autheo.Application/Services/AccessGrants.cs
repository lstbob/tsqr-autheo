namespace TSQR.Autheo.Application.Services;

public sealed record AccessGrants
{
    private const string PlatformPrefix = "platform.";
    private const string DefaultRole = "Regular";

    private static readonly Dictionary<string, int> RoleRank = new(StringComparer.Ordinal)
    {
        ["Admin"] = 4,
        ["LocationCoordinator"] = 3,
        ["Repairman"] = 2,
        ["Regular"] = 1,
    };

    public string Role { get; }
    public IReadOnlyList<string> Permissions { get; }

    private AccessGrants(string role, IEnumerable<string> permissions)
    {
        Role = role;
        Permissions = permissions
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public static AccessGrants FromLegacyRole(string role, IEnumerable<string> permissions) =>
        new(role, permissions);

    public static AccessGrants Compose(IEnumerable<RoleGrant> grants, int? activeCommunityId)
    {
        var permissions = new List<string>();
        var bestRole = DefaultRole;
        var bestRank = 0;

        foreach (var grant in grants)
        {
            var isPlatform = grant.CommunityId is null;
            if (!isPlatform && !(activeCommunityId is > 0 && grant.CommunityId == activeCommunityId))
                continue;

            foreach (var permission in grant.Permissions ?? [])
            {
                if (string.IsNullOrWhiteSpace(permission))
                    continue;
                if (!isPlatform && permission.StartsWith(PlatformPrefix, StringComparison.Ordinal))
                    continue;
                permissions.Add(permission);
            }

            if (grant.Role is not null
                && RoleRank.TryGetValue(grant.Role, out var rank)
                && rank > bestRank)
            {
                bestRank = rank;
                bestRole = grant.Role;
            }
        }

        return new AccessGrants(bestRole, permissions);
    }
}
