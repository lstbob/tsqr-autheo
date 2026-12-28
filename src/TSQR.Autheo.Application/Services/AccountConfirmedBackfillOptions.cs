namespace TSQR.Autheo.Application.Services;

public sealed class AccountConfirmedBackfillOptions
{
    public const string SectionName = "AccountConfirmedBackfill";

    public int BatchSize { get; set; } = 500;
}
