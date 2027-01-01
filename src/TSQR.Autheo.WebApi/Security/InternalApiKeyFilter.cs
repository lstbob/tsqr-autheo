using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TSQR.Autheo.WebApi.Controllers.Dtos;

namespace TSQR.Autheo.WebApi.Security;

public sealed class InternalApiKeyFilter(InternalCallerAuthenticator internalCaller) : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (internalCaller.IsAuthenticated(context.HttpContext.Request))
            return;

        context.Result = new ObjectResult(
            new ErrorResponse("Forbidden", "This endpoint is for internal service calls only."))
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };
    }
}
