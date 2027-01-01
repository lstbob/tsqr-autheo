using TSQR.Autheo.Application.Services;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class ListUserRolesHandler(IUserRoleReader reader)
    : IInteractor<ListUserRolesQuery, Result<UserRolePage>>
{
    public const int MaxPageSize = 500;

    public async Task<Result<UserRolePage>> ExecuteAsync(ListUserRolesQuery query, CancellationToken ct = default)
    {
        if (query.Page < 1)
            return new ValidationError("Page", "Page must be at least 1.");
        if (query.PageSize < 1 || query.PageSize > MaxPageSize)
            return new ValidationError("PageSize", $"PageSize must be between 1 and {MaxPageSize}.");

        return await reader.ListNonRegularAsync(query.Page, query.PageSize, ct);
    }
}
