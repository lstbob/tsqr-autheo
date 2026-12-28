using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class ConfirmedAccountReader(ISqlUnitOfWork uow) : IConfirmedAccountReader
{
    public async Task<IReadOnlyList<ConfirmedAccount>> ListAfterAsync(
        Guid afterUserId, int limit, CancellationToken ct = default)
    {
        var rows = await uow.Connection.QueryAsync<ConfirmedAccount>(
            @"SELECT Id AS UserId, Email, FullName
              FROM Users
              WHERE IsEmailConfirmed AND Id > @After
              ORDER BY Id
              LIMIT @Limit",
            new { After = afterUserId, Limit = limit });
        return rows.ToList();
    }
}
