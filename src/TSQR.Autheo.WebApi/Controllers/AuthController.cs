using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using TSQR.Autheo.Application.Commands;
using TSQR.Autheo.Application.Errors;
using TSQR.Autheo.Application.Services;
using TSQR.Autheo.WebApi.Controllers.Dtos;
using TSQR.Autheo.WebApi.RateLimiting;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.WebApi.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    IInteractor<RegisterCommand, Result<RegisteredUser>> register,
    IInteractor<LoginCommand, Result<AuthTokenResponse>> login,
    IInteractor<RefreshCommand, Result<AuthTokenResponse>> refresh,
    IInteractor<RevokeCommand, Result> revoke,
    IInteractor<MeQuery, Result<UserInfo>> me,
    IInteractor<ChangePasswordCommand, Result> changePassword,
    IInteractor<ChangeEmailCommand, Result> changeEmail,
    IInteractor<ForgotPasswordCommand, Result> forgotPassword,
    IInteractor<ResetPasswordCommand, Result> resetPassword,
    IConfiguration configuration,
    IJwtTokenService jwt) : ControllerBase
{
    private const string InternalApiKeyHeader = "X-Internal-Api-Key";

    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimitPolicies.Register)]
    [ProducesResponseType(typeof(RegisteredUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(RegisterRequest req, CancellationToken ct)
    {
        var result = await register.ExecuteAsync(
            new RegisterCommand(req.Email, req.Password, req.FullName),
            ct);

        return result.IsSuccess
            ? Ok(new RegisteredUserDto(
                result.Value.Id, result.Value.Email, result.Value.FullName, result.Value.Role))
            : ToError(result.Error);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimitPolicies.Login)]
    [ProducesResponseType(typeof(AuthTokenResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Login(LoginRequest req, CancellationToken ct)
    {
        var result = await login.ExecuteAsync(new LoginCommand(req.Email, req.Password, ClientIp), ct);
        return result.IsSuccess ? Ok(Map(result.Value)) : ToError(result.Error);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthTokenResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Refresh(RefreshRequest req, CancellationToken ct)
    {
        var result = await refresh.ExecuteAsync(new RefreshCommand(req.RefreshToken, ClientIp), ct);
        return result.IsSuccess ? Ok(Map(result.Value)) : ToError(result.Error);
    }

    [HttpPost("revoke")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Revoke(RevokeRequest req, CancellationToken ct)
    {
        await revoke.ExecuteAsync(new RevokeCommand(req.RefreshToken, ClientIp), ct);
        return Ok();
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserInfoDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var sub = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                  ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (sub is null || !Guid.TryParse(sub, out var uid))
            return Unauthorized();

        var result = await me.ExecuteAsync(new MeQuery(uid), ct);
        return result.IsSuccess
            ? Ok(new UserInfoDto(result.Value.Id, result.Value.Email, result.Value.FullName, result.Value.Role))
            : ToError(result.Error);
    }

    [Authorize]
    [EnableRateLimiting(AuthRateLimitPolicies.Login)]
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest req, CancellationToken ct)
    {
        var sub = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                  ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (sub is null || !Guid.TryParse(sub, out var uid))
            return Unauthorized();

        var result = await changePassword.ExecuteAsync(new ChangePasswordCommand(uid, req.CurrentPassword, req.NewPassword, ClientIp), ct);
        return result.IsSuccess ? Ok() : ToError(result.Error);
    }

    [Authorize]
    [HttpPost("change-email")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ChangeEmail(ChangeEmailRequest req, CancellationToken ct)
    {
        // Only the identity service may perform this change; it has already
        // verified ownership of the new address out of band.
        if (!IsInternalCaller())
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new ErrorResponse("Forbidden", "This endpoint is for internal service calls only."));

        var sub = User.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)
                  ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (sub is null || !Guid.TryParse(sub, out var uid))
            return Unauthorized();

        var result = await changeEmail.ExecuteAsync(new ChangeEmailCommand(uid, req.NewEmail), ct);
        return result.IsSuccess ? Ok() : ToError(result.Error);
    }

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [EnableRateLimiting(AuthRateLimitPolicies.ForgotPassword)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest req, CancellationToken ct)
    {
        await forgotPassword.ExecuteAsync(new ForgotPasswordCommand(req.Email), ct);
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest req, CancellationToken ct)
    {
        var result = await resetPassword.ExecuteAsync(new ResetPasswordCommand(req.Token, req.NewPassword, ClientIp), ct);
        return result.IsSuccess ? Ok() : ToError(result.Error);
    }

    /// <summary>
    /// Internal token exchange used by the gateway and identity. This route is
    /// deliberately outside <c>/api</c> so the gateway's public catch-all
    /// routes cannot expose it.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("/internal/auth/exchange")]
    [ProducesResponseType(typeof(ExchangeTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status403Forbidden)]
    public IActionResult Exchange(ExchangeTokenRequest req)
    {
        if (!IsInternalCaller())
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new ErrorResponse("Forbidden", "This endpoint is for internal service calls only."));

        var authorization = Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return Unauthorized();

        var token = authorization["Bearer ".Length..].Trim();
        try
        {
            var (accessToken, expiresAt) = jwt.IssueServiceToken(token, req.Audience);
            return Ok(new ExchangeTokenResponse(accessToken, expiresAt));
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new ErrorResponse("invalid_audience", ex.Message));
        }
    }

    [AllowAnonymous]
    [HttpGet("health")]
    public IActionResult Health() => Ok(new { status = "ok", service = "tsqr-autheo", time = DateTime.UtcNow });

    private bool IsInternalCaller()
    {
        var expected = configuration["InternalApi:Key"];
        if (string.IsNullOrWhiteSpace(expected))
            return false;

        var provided = Request.Headers[InternalApiKeyHeader].ToString();
        if (provided.Length != expected.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(expected));
    }

    private static AuthTokenResponseDto Map(AuthTokenResponse t) =>
        new(t.AccessToken, t.RefreshToken, t.ExpiresIn, t.ExpiresAt,
            new UserInfoDto(t.User.Id, t.User.Email, t.User.FullName, t.User.Role));

    private IActionResult ToError(Error err) => err switch
    {
        DependencyUnavailableError e => StatusCode(
            StatusCodes.Status503ServiceUnavailable,
            new ErrorResponse(e.Code, e.Message)),
        NotFoundError e => NotFound(new ErrorResponse(e.Code, e.Message)),
        _ => BadRequest(new ErrorResponse(err.Code, err.Message)),
    };
}