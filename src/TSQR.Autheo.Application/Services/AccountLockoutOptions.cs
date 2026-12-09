namespace TSQR.Autheo.Application.Services;

public sealed class AccountLockoutOptions
{
    public int MaxFailedAttempts { get; init; } = 5;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan LockoutDuration { get; init; } = TimeSpan.FromMinutes(15);
}
