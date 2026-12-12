namespace TSQR.Autheo.Application.Services;

public sealed class IdentityServiceOptions
{
    public const string SectionName = "Identity";

    public string BaseUrl { get; set; } = string.Empty;
    public string InternalApiKey { get; set; } = string.Empty;
    public bool UseRoleGrants { get; set; }
}
