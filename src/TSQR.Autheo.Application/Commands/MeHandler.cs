using TSQR.Autheo.Domain;
using TSQR.Common.Errors;
using TSQR.Common.Interactors;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Commands;

public sealed class MeHandler(IUserRepository userRepo)
    : IInteractor<MeQuery, Result<UserInfo>>
{
    public async Task<Result<UserInfo>> ExecuteAsync(MeQuery query, CancellationToken ct = default)
    {
        var user = await userRepo.GetByIdAsync(new UserId(query.UserId), ct);
        if (user is null)
            return new NotFoundError("UserNotFound", "User not found.");
        return new UserInfo(user.Id.Value, user.Email, user.FullName, user.Role.ToClaimValue(), user.MemberId);
    }
}