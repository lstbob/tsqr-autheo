namespace TSQR.Autheo.Application.Commands;

public record LoginCommand(string Email, string Password, string? ClientIp);

public record RefreshCommand(string RefreshToken, string? ClientIp);

public record RevokeCommand(string RefreshToken, string? ClientIp);

public record ChangePasswordCommand(Guid UserId, string CurrentPassword, string NewPassword, string? ClientIp = null);

public record MeQuery(Guid UserId);

public record ListUserRolesQuery(int Page = 1, int PageSize = 100);
