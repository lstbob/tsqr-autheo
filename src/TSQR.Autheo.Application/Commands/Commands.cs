namespace TSQR.Autheo.Application.Commands;

public record RegisterCommand(string Email, string Password, string FullName);

public record LoginCommand(string Email, string Password, string? ClientIp);

public record RefreshCommand(string RefreshToken, string? ClientIp);

public record RevokeCommand(string RefreshToken, string? ClientIp);

public record ChangePasswordCommand(Guid UserId, string CurrentPassword, string NewPassword, string? ClientIp = null);

public record ChangeEmailCommand(Guid UserId, string NewEmail);

public record MeQuery(Guid UserId);