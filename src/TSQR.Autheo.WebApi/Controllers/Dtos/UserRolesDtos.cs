namespace TSQR.Autheo.WebApi.Controllers.Dtos;

public record UserRoleItemDto(Guid Sub, string Role);

public record UserRolePageDto(IReadOnlyList<UserRoleItemDto> Items, int Page, int PageSize, long TotalCount);
