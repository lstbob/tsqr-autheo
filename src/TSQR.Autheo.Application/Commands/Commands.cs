using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Application.Commands;

public record RegisterCommand(string Email, string Password, string FullName, RoleName? Role, Guid? MemberId);

public record LoginCommand(string Email, string Password, string? ClientIp);

public record RefreshCommand(string RefreshToken, string? ClientIp);

public record RevokeCommand(string RefreshToken, string? ClientIp);

public record ChangePasswordCommand(Guid UserId, string CurrentPassword, string NewPassword);

public record ChangeEmailCommand(Guid UserId, string NewEmail);

public record MeQuery(Guid UserId);