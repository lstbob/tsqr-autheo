using TSQR.Autheo.Domain;
using TSQR.Common.Results;

namespace TSQR.Autheo.Application.Services;

public interface IRoleGrantSource
{
    Task<Result<AccessGrants>> ResolveAsync(User user, int? communityId, CancellationToken ct = default);
}
