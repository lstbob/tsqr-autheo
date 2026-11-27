using System.ComponentModel.DataAnnotations;

namespace TSQR.Autheo.WebApi.Controllers.Dtos;

public record RegisterRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(6)] string Password,
    [Required] string FullName);

public record LoginRequest([Required, EmailAddress] string Email, [Required] string Password);

public record RefreshRequest([Required] string RefreshToken);

public record RevokeRequest([Required] string RefreshToken);

public record ChangePasswordRequest([Required] string CurrentPassword, [Required, MinLength(6)] string NewPassword);

public record ChangeEmailRequest([Required, EmailAddress] string NewEmail);

public record ForgotPasswordRequest([Required, EmailAddress] string Email);

public record ResetPasswordRequest([Required] string Token, [Required, MinLength(6)] string NewPassword);

public record ExchangeTokenRequest([Required] string Audience);

public record ExchangeTokenResponse(string AccessToken, DateTime ExpiresAt);

public record AuthTokenResponseDto(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    DateTime ExpiresAt,
    UserInfoDto User);

public record UserInfoDto(Guid Id, string Email, string FullName, string Role);

public record RegisteredUserDto(Guid Id, string Email, string FullName, string Role);