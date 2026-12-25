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
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                "UPDATE Users SET FullName = @FullName WHERE Id = @Id", connection);
            command.Parameters.AddWithValue("FullName", trigger.ChangedFullName);
            command.Parameters.AddWithValue("Id", user.Id.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await inner.UpdateAsync(user, cancellationToken);
    }
}
