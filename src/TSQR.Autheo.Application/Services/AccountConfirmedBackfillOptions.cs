using Microsoft.Extensions.Options;

namespace TSQR.Autheo.Application.Services;

public sealed class AccountConfirmedBackfillOptions
{
    public const string SectionName = "AccountConfirmedBackfill";

    public int BatchSize { get; set; } = 500;
}

public sealed class AccountConfirmedBackfillOptionsValidator : IValidateOptions<AccountConfirmedBackfillOptions>
{
    public ValidateOptionsResult Validate(string? name, AccountConfirmedBackfillOptions options) =>
        options.BatchSize < 1
            ? ValidateOptionsResult.Fail(
                $"{AccountConfirmedBackfillOptions.SectionName}:{nameof(options.BatchSize)} must be at least 1.")
            : ValidateOptionsResult.Success;
}
