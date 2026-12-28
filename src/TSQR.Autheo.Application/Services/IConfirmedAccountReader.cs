namespace TSQR.Autheo.Application.Services;

public record ConfirmedAccount(Guid UserId, string Email);

public interface IConfirmedAccountReader
{
    Task<IReadOnlyList<ConfirmedAccount>> ListAfterAsync(
        Guid afterUserId, int limit, CancellationToken cancellationToken = default);
}
