using System.Net;
using System.Net.Sockets;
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
}
