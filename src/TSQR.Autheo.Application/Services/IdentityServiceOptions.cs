namespace TSQR.Autheo.Application.Services;

public sealed class IdentityServiceOptions
{
    public const string SectionName = "Identity";

    public string InternalApiKey { get; set; } = string.Empty;
}
