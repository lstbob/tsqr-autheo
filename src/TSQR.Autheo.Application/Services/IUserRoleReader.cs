namespace TSQR.Autheo.Application.Services;

public record UserRoleRow(Guid Sub, string Role);

public record UserRolePage(IReadOnlyList<UserRoleRow> Items, int Page, int PageSize, long TotalCount);

public interface IUserRoleReader
{
    Task<UserRolePage> ListNonRegularAsync(int page, int pageSize, CancellationToken cancellationToken = default);
}
