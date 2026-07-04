namespace TSQR.Autheo.Application.Commands;

public record AuthTokenResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    DateTime ExpiresAt,
    UserInfo User);

public record UserInfo(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    Guid? MemberId);