using System.Net.Sockets;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.Infrastructure.Dapper;

public interface ISqlUnitOfWork : IUnitOfWork
{
    ISqlConnection Connection { get; }

    Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}