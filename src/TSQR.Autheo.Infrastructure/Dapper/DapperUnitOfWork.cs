using Npgsql;

namespace TSQR.Autheo.Infrastructure.Dapper;

public sealed class DapperUnitOfWork(string connectionString) : ISqlUnitOfWork, IDisposable
{
    private readonly NpgsqlConnection _connection = new(connectionString);
    private NpgsqlTransaction? _transaction;
    private DapperConnection? _connectionAdapter;
    private bool _disposed;

    public ISqlConnection Connection
    {
        get
        {
            EnsureTransaction();
            return _connectionAdapter!;
        }
    }

    private void EnsureTransaction()
    {
        if (_transaction is not null) return;
        if (_connection.State != System.Data.ConnectionState.Open)
            _connection.Open();
        _transaction = _connection.BeginTransaction();
        _connectionAdapter = new DapperConnection(_connection, _transaction);
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is null) return 0;
        try
        {
            await _transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseTransaction();
        }

        return 0;
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is null) return;
        try
        {
            await _transaction.RollbackAsync(cancellationToken);
        }
        finally
        {
            ReleaseTransaction();
        }
    }

    private void ReleaseTransaction()
    {
        _transaction?.Dispose();
        _transaction = null;
        _connectionAdapter = null;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            if (_transaction is not null)
            {
                try { _transaction.Rollback(); } catch { }
                _transaction.Dispose();
            }
            _connection.Dispose();
            _disposed = true;
        }
    }
}