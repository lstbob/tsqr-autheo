using Microsoft.Extensions.Options;

namespace TSQR.Autheo.Application.Services;

public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Audience))
            return ValidateOptionsResult.Fail("Jwt:Audience is required.");

        if (string.IsNullOrWhiteSpace(options.UserAudience))
            return ValidateOptionsResult.Fail("Jwt:UserAudience is required.");

        if (options.ServiceTokenExpirationMinutes <= 0)
            return ValidateOptionsResult.Fail(
                "Jwt:ServiceTokenExpirationMinutes must be greater than zero.");

        var serviceAudiences = options.GetServiceAudiences();
        if (serviceAudiences.Count == 0)
            return ValidateOptionsResult.Fail(
                "Jwt:ServiceAudiences must contain at least one audience.");

        if (serviceAudiences.Any(audience =>
                string.Equals(audience, options.UserAudience, StringComparison.Ordinal)))
        {
            return ValidateOptionsResult.Fail(
                "Jwt:ServiceAudiences must not include the user audience.");
        }

        var exchangeSources = options.GetExchangeSourceAudiences();
        if (exchangeSources.Count == 0)
            return ValidateOptionsResult.Fail(
                "Jwt:ExchangeSourceAudiences must contain at least one audience.");

        if (!exchangeSources.Any(audience =>
                string.Equals(audience, options.UserAudience, StringComparison.Ordinal)))
        {
            return ValidateOptionsResult.Fail(
                "Jwt:ExchangeSourceAudiences must include Jwt:UserAudience.");
        }

        try
        {
            using var material = JwtKeyMaterial.Create(options);
            return ValidateOptionsResult.Success;
        }
        catch (Exception ex)
        {
            return ValidateOptionsResult.Fail(
                $"Invalid JWT configuration: {ex.Message}");
        }
    }
}
