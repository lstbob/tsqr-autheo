namespace TSQR.Autheo.Application.Services;

public sealed record RoleGrant(int? CommunityId, string Role, IReadOnlyList<string> Permissions);
