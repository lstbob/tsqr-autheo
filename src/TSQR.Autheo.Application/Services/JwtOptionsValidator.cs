using Microsoft.Extensions.Options;

namespace TSQR.Autheo.Application.Services;

public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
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
