using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Controllers.Dtos;
using TSQR.Autheo.WebApi.Security;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.WebApi.Controllers;

[ApiController]
public sealed class InternalUsersController(
    IInteractor<ListUserRolesQuery, Result<UserRolePage>> listRoles) : ControllerBase
{
    [AllowAnonymous]
    [ServiceFilter(typeof(InternalApiKeyFilter))]
    [HttpGet("/internal/users/roles")]
    [ProducesResponseType(typeof(UserRolePageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListRoles(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken ct = default)
    {
        var result = await listRoles.ExecuteAsync(new ListUserRolesQuery(page, pageSize), ct);
        if (!result.IsSuccess)
            return BadRequest(new ErrorResponse(result.Error.Code, result.Error.Message));

        var data = result.Value;
        return Ok(new UserRolePageDto(
            data.Items.Select(i => new UserRoleItemDto(i.Sub, i.Role)).ToList(),
            data.Page, data.PageSize, data.TotalCount));
    }
}
