namespace TSQR.Autheo.Domain;

public enum RoleName
{
    /// <summary>Maps to ToolLibrary.MembershipType.Regular (1)</summary>
    Regular = 1,

    /// <summary>Maps to ToolLibrary.MembershipType.Repairman (2)</summary>
    Repairman = 2,

    /// <summary>Maps to ToolLibrary.MembershipType.LocationCoordinator (3)</summary>
    LocationCoordinator = 3,

    /// <summary>Maps to ToolLibrary.MembershipType.Admin (4)</summary>
    Admin = 4,
}

public static class RoleNameExtensions
{
    /// <summary>String used as the JWT <c>role</c> claim value. The tool-lib's
    /// <c>[Authorize(Roles=...)]</c> policies match case-insensitively against
    /// these names, which mirror the ToolLibrary <c>MembershipType</c> enum
    /// names exactly.</summary>
    public static string ToClaimValue(this RoleName role) => role switch
    {
        RoleName.Regular => "Regular",
        RoleName.Repairman => "Repairman",
        RoleName.LocationCoordinator => "LocationCoordinator",
        RoleName.Admin => "Admin",
        _ => role.ToString(),
    };

    public static RoleName FromClaimValue(string? value) => value switch
    {
        "Regular" => RoleName.Regular,
        "Repairman" => RoleName.Repairman,
        "LocationCoordinator" => RoleName.LocationCoordinator,
        "Admin" => RoleName.Admin,
        _ => throw new ArgumentOutOfRangeException(nameof(value), $"Unknown role '{value}'."),
    };
}