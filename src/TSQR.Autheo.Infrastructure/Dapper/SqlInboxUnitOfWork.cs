using TSQR.Common.Messaging;

namespace TSQR.Autheo.Infrastructure.Dapper;

public sealed class SqlInboxUnitOfWork(ISqlUnitOfWork unitOfWork) : IInboxUnitOfWork
{
    public Task BeginAsync(CancellationToken cancellationToken = default)
    {
        _ = unitOfWork.Connection;
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken = default) =>
        unitOfWork.SaveChangesAsync(cancellationToken);

    public Task RollbackAsync(CancellationToken cancellationToken = default) =>
        unitOfWork.RollbackAsync(cancellationToken);
}
