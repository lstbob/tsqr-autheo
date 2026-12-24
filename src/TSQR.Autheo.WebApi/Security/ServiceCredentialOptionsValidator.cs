using Microsoft.Extensions.Options;

namespace TSQR.Autheo.WebApi.Security;

public sealed class ServiceCredentialOptionsValidator : IValidateOptions<ServiceCredentialOptions>
{
    public ValidateOptionsResult Validate(string? name, ServiceCredentialOptions options) =>
        !string.IsNullOrWhiteSpace(options.Gateway)
        && string.Equals(options.Gateway, options.Identity, StringComparison.Ordinal)
            ? ValidateOptionsResult.Fail(
                $"{ServiceCredentialOptions.SectionName}: each service needs a different credential.")
            : ValidateOptionsResult.Success;
}
