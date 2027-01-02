using TSQR.Autheo.Application.Services;

namespace TSQR.Autheo.Infrastructure.Dapper.Repositories;

public sealed class UserRoleReader(ISqlUnitOfWork uow) : IUserRoleReader
{
    public async Task<UserRolePage> ListNonRegularAsync(int page, int pageSize, CancellationToken ct = default)
    {
        var total = await uow.Connection.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM Users WHERE RoleName <> 'Regular'");
        var rows = await uow.Connection.QueryAsync<UserRoleRow>(
            @"SELECT Id AS Sub, RoleName AS Role
              FROM Users
              WHERE RoleName <> 'Regular'
              ORDER BY Id
              LIMIT @Limit OFFSET @Offset",
            new { Limit = pageSize, Offset = (long)(page - 1) * pageSize });
        return new UserRolePage(rows.ToList(), page, pageSize, total);
    }
}
