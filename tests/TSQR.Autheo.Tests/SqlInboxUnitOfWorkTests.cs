using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.Tests;

public class SqlInboxUnitOfWorkTests
{
    private sealed class RecordingSqlUnitOfWork : ISqlUnitOfWork
    {
        public int ConnectionReads { get; private set; }
        public int Saves { get; private set; }
        public int Rollbacks { get; private set; }

        public ISqlConnection Connection
        {
            get
            {
                ConnectionReads++;
                return null!;
            }
        }

        public Exception? SaveFailure { get; init; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            if (SaveFailure is not null) throw SaveFailure;
            return Task.FromResult(0);
        }

        public Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            Rollbacks++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task BeginAsync_opens_the_transaction_of_the_sql_unit_of_work()
    {
        var inner = new RecordingSqlUnitOfWork();
        IInboxUnitOfWork unitOfWork = new SqlInboxUnitOfWork(inner);

        await unitOfWork.BeginAsync(CancellationToken.None);

        Assert.True(inner.ConnectionReads >= 1);
        Assert.Equal(0, inner.Saves);
        Assert.Equal(0, inner.Rollbacks);
    }

    [Fact]
    public async Task CommitAsync_saves_the_sql_unit_of_work()
    {
        var inner = new RecordingSqlUnitOfWork();
        IInboxUnitOfWork unitOfWork = new SqlInboxUnitOfWork(inner);

        await unitOfWork.CommitAsync(CancellationToken.None);

        Assert.Equal(1, inner.Saves);
        Assert.Equal(0, inner.Rollbacks);
    }

    [Fact]
    public async Task RollbackAsync_rolls_back_the_sql_unit_of_work()
    {
        var inner = new RecordingSqlUnitOfWork();
        IInboxUnitOfWork unitOfWork = new SqlInboxUnitOfWork(inner);

        await unitOfWork.RollbackAsync(CancellationToken.None);

        Assert.Equal(1, inner.Rollbacks);
        Assert.Equal(0, inner.Saves);
    }

    [Fact]
    public async Task CommitAsync_lets_the_error_of_the_sql_unit_of_work_reach_the_caller()
    {
        var failure = new InvalidOperationException("commit failed");
        var inner = new RecordingSqlUnitOfWork { SaveFailure = failure };
        IInboxUnitOfWork unitOfWork = new SqlInboxUnitOfWork(inner);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => unitOfWork.CommitAsync(CancellationToken.None));

        Assert.Same(failure, thrown);
        Assert.Equal(1, inner.Saves);
    }
}
