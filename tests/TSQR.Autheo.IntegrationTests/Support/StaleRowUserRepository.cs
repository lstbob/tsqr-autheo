using Npgsql;
using TSQR.Autheo.Domain;

namespace TSQR.Autheo.IntegrationTests;

public sealed class StaleRowSwitch
{
    public Guid? TargetUserId { get; set; }
    public string ChangedFullName { get; } = "Changed by another connection";
}

public sealed class StaleRowUserRepository(
    IUserRepository inner,
    StaleRowSwitch trigger,
    string connectionString) : IUserRepository
{
    public Task<User?> GetByIdAsync(UserId id, CancellationToken cancellationToken = default) =>
        inner.GetByIdAsync(id, cancellationToken);

    public Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        inner.GetByEmailAsync(email, cancellationToken);

    public Task<bool> TryAddAsync(User user, CancellationToken cancellationToken = default) =>
        inner.TryAddAsync(user, cancellationToken);

    public Task<bool> TryDeleteAsync(User user, CancellationToken cancellationToken = default) =>
        inner.TryDeleteAsync(user, cancellationToken);

    public async Task UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        if (trigger.TargetUserId == user.Id.Value)
            await ChangeFullNameAsync(user.Id.Value, cancellationToken);

        await inner.UpdateAsync(user, cancellationToken);
    }

    public async Task RecordLoginAsync(UserId id, DateTime at, CancellationToken cancellationToken = default)
    {
        if (trigger.TargetUserId == id.Value)
            await ChangeFullNameAsync(id.Value, cancellationToken);

        await inner.RecordLoginAsync(id, at, cancellationToken);
    }

    private async Task ChangeFullNameAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "UPDATE Users SET FullName = @FullName WHERE Id = @Id", connection);
        command.Parameters.AddWithValue("FullName", trigger.ChangedFullName);
        command.Parameters.AddWithValue("Id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<bool> TryRehashPasswordAsync(
        UserId id,
        string expectedHash,
        string newHash,
        DateTime at,
        CancellationToken cancellationToken = default) =>
        inner.TryRehashPasswordAsync(id, expectedHash, newHash, at, cancellationToken);
}
