namespace TSQR.Autheo.WebApi.Security;

public sealed class ServiceCredentialOptions
{
    public const string SectionName = "ServiceCredentials";

    public string Gateway { get; set; } = string.Empty;

    public string Identity { get; set; } = string.Empty;
}
