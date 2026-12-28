using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using TSQR.Autheo.Infrastructure.Dapper;
using TSQR.Common.Messaging;
using Testcontainers.RabbitMq;
using static TSQR.Autheo.IntegrationTests.MembershipEvents;

namespace TSQR.Autheo.IntegrationTests;

[Collection(AutheoCollection.Name)]
public sealed class BrokerDownIntegrationTests(AutheoFixture fixture)
{
    private const string BrokerUser = "dummy-broker-user";
    private const string BrokerPassword = "dummy-broker-password";

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private AutheoWebApplicationFactory UnreachableBrokerFactory(int port, bool projectionResolver = false) =>
        new(fixture.ConnectionString, fixture.SigningKey, useProjectionResolver: projectionResolver,
            broker: new BrokerSettings("127.0.0.1", port, BrokerUser, BrokerPassword));

    [Fact]
    public async Task Autheo_starts_and_signs_users_in_without_a_broker()
    {
        var account = await fixture.RegisterAccountAsync();
        await using var factory = UnreachableBrokerFactory(FreePort());

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "10.9.8.7");
        await Task.Delay(TimeSpan.FromSeconds(2));
        var response = await TestAccounts.LoginRawAsync(client, account.Email, account.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_consumer_start_is_repeated_until_the_broker_is_reachable()
    {
        var port = FreePort();
        await using var factory = UnreachableBrokerFactory(port, projectionResolver: true);
        using var client = factory.CreateClient();
        await Task.Delay(TimeSpan.FromSeconds(2));
        var account = await fixture.RegisterAccountAsync();

        await using var broker = new RabbitMqBuilder("rabbitmq:4")
            .WithUsername(BrokerUser)
            .WithPassword(BrokerPassword)
            .WithPortBinding(port, 5672)
            .Build();
        await broker.StartAsync();

        var settings = new BrokerSettings("127.0.0.1", port, BrokerUser, BrokerPassword);
        var join = Joined(account.Id, 7, At(9));
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        var recorded = false;
        while (!recorded && DateTime.UtcNow < deadline)
        {
            try
            {
                await settings.WaitForConsumerQueueAsync(TimeSpan.FromSeconds(5));
                await settings.PublishAsync(join, NameOf(join));
                await WaitForInboxRowAsync(fixture.ConnectionString, join.EventId, TimeSpan.FromSeconds(10));
                recorded = true;
            }
            catch (Exception)
            {
                await Task.Delay(1000);
            }
        }

        Assert.True(recorded, "The consumer did not start after the broker became reachable.");
        Assert.True(await fixture.ScalarAsync<bool>(
            "SELECT COALESCE(bool_or(left_at IS NULL), FALSE) FROM community_memberships WHERE user_id = @U AND community_id = 7",
            ("U", account.Id)));
    }

    private async Task SeedAdminAsync(string connectionString)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            @"INSERT INTO Users (Id, Email, PasswordHash, FullName, RoleName, IsActive, IsEmailConfirmed, CreatedAt, UpdatedAt, LastLoginAt)
              VALUES (@Id, @Email, @Hash, 'Outbox Administrator', 'Admin', TRUE, TRUE, now(), now(), NULL)",
            connection);
        command.Parameters.AddWithValue("Id", Guid.NewGuid());
        command.Parameters.AddWithValue("Email", TestAccounts.AdminEmail);
        command.Parameters.AddWithValue("Hash", new TSQR.Autheo.Application.Services.Pbkdf2PasswordHasher().Hash(TestAccounts.Password));
        await command.ExecuteNonQueryAsync();
    }

    private static async Task PublishPendingAsync(AutheoWebApplicationFactory factory, OutboxProbeEvent integrationEvent)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ICrossDomainEventBus>().PublishAsync(integrationEvent);
        await scope.ServiceProvider.GetRequiredService<ISqlUnitOfWork>().SaveChangesAsync();
    }

    private async Task<T?> ScalarAsync<T>(string connectionString, string sql, Guid id)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("Id", id);
        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }

    [Fact]
    public async Task Autheo_starts_and_signs_users_in_without_a_broker_with_the_publisher()
    {
        var connectionString = await fixture.CreateIsolatedDatabaseAsync();
        await SeedAdminAsync(connectionString);
        await using var factory = new AutheoWebApplicationFactory(
            connectionString, fixture.SigningKey,
            broker: new BrokerSettings("127.0.0.1", FreePort(), BrokerUser, BrokerPassword));
        var pending = OutboxProbeEvent.New();

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "10.9.8.6");
        await PublishPendingAsync(factory, pending);
        var attempted = false;
        for (var i = 0; i < 240 && !attempted; i++)
        {
            attempted = await ScalarAsync<bool>(
                connectionString,
                "SELECT Attempts >= 1 AND LastError IS NOT NULL FROM OutboxMessages WHERE EventId = @Id",
                pending.EventId);
            if (!attempted)
                await Task.Delay(250);
        }

        var response = await TestAccounts.LoginRawAsync(client, TestAccounts.AdminEmail, TestAccounts.Password);

        Assert.True(attempted, "The publisher did not try the pending message.");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(await ScalarAsync<bool>(
            connectionString, "SELECT ProcessedOn IS NOT NULL FROM OutboxMessages WHERE EventId = @Id", pending.EventId));
    }

    [Fact]
    public async Task The_outbox_publisher_start_is_repeated_until_the_broker_is_reachable()
    {
        var port = FreePort();
        var connectionString = await fixture.CreateIsolatedDatabaseAsync();
        await using var factory = new AutheoWebApplicationFactory(
            connectionString, fixture.SigningKey,
            broker: new BrokerSettings("127.0.0.1", port, BrokerUser, BrokerPassword));
        using var client = factory.CreateClient();
        var pending = OutboxProbeEvent.New("before the broker came up");
        await PublishPendingAsync(factory, pending);
        await Task.Delay(TimeSpan.FromSeconds(2));

        await using var broker = new RabbitMqBuilder("rabbitmq:4")
            .WithUsername(BrokerUser)
            .WithPassword(BrokerPassword)
            .WithPortBinding(port, 5672)
            .Build();
        await broker.StartAsync();
        var settings = new BrokerSettings("127.0.0.1", port, BrokerUser, BrokerPassword);
        var queue = "outbox-probe-" + Guid.NewGuid().ToString("N");
        await settings.BindProbeQueueAsync(queue, OutboxProbeEvent.EventName);
        var afterBinding = OutboxProbeEvent.New("after the queue was bound");
        await PublishPendingAsync(factory, afterBinding);

        ReceivedMessage? received = null;
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        while (received is null && DateTime.UtcNow < deadline)
        {
            var message = await settings.ReceiveAsync(queue, TimeSpan.FromSeconds(5));
            if (message?.MessageId == afterBinding.EventId.ToString())
                received = message;
        }

        Assert.NotNull(received);
        var processed = false;
        for (var i = 0; i < 240 && !processed; i++)
        {
            processed = await ScalarAsync<bool>(
                connectionString, "SELECT ProcessedOn IS NOT NULL FROM OutboxMessages WHERE EventId = @Id", pending.EventId);
            if (!processed)
                await Task.Delay(250);
        }

        Assert.True(processed);
    }
}
