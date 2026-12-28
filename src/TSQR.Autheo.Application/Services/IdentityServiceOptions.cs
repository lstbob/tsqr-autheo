namespace TSQR.Autheo.Application.Services;

public sealed class IdentityServiceOptions
{
    public const string SectionName = "Identity";

    public bool UseRoleGrants { get; set; }
    public string BaseUrl { get; set; } = string.Empty;
    public string InternalApiKey { get; set; } = string.Empty;
}
