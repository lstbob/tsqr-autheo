using Npgsql;
using TSQR.Autheo.Application.IntegrationEvents;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

public static class MembershipEvents
{
    public const string Consumer = "tsqr-autheo";

    public static DateTime At(int hour) => new(2026, 1, 1, hour, 0, 0, DateTimeKind.Utc);

    public static MemberJoinedCommunity Joined(
        Guid userId, int? communityId, DateTime occurredOn, Guid? eventId = null) =>
        new()
        {
            EventId = eventId ?? Guid.NewGuid(),
            OccurredOn = occurredOn,
            CommunityId = communityId,
            UserId = userId,
        };

    public static MemberLeftCommunity Left(
        Guid userId, int? communityId, DateTime occurredOn, Guid? eventId = null) =>
        new()
        {
            EventId = eventId ?? Guid.NewGuid(),
            OccurredOn = occurredOn,
            CommunityId = communityId,
            UserId = userId,
        };

    public static UserEmailChanged EmailChanged(Guid userId, string email, int version) =>
        new()
        {
            EventId = Guid.NewGuid(),
            OccurredOn = DateTime.UtcNow,
            UserId = userId,
            NewEmail = email,
            EmailVersion = version,
        };

    public static UserNameChanged NameChanged(Guid userId, string name, int version) =>
        new()
        {
            EventId = Guid.NewGuid(),
            OccurredOn = DateTime.UtcNow,
            UserId = userId,
            FullName = name,
            NameVersion = version,
        };

    public static UserRegistered Registered(
        Guid userId, string email, string name = "Ada Lovelace", DateTime? occurredOn = null, Guid? eventId = null) =>
        new()
        {
            EventId = eventId ?? Guid.NewGuid(),
            OccurredOn = occurredOn ?? DateTime.UtcNow.AddHours(-1),
            UserId = userId,
            Email = email,
            FullName = name,
        };

    public static string NameOf(IntegrationEvent integrationEvent) => integrationEvent switch
    {
        MemberJoinedCommunity => "MemberJoinedCommunity",
        MemberLeftCommunity => "MemberLeftCommunity",
        UserEmailChanged => "UserEmailChanged",
        UserNameChanged => "UserNameChanged",
        UserRegistered => "UserRegistered",
        _ => throw new ArgumentOutOfRangeException(nameof(integrationEvent)),
    };

    public static Task PublishAsync(
        AutheoWebApplicationFactory factory, IntegrationEvent integrationEvent, Guid? messageId = null) =>
        factory.Broker!.PublishAsync(integrationEvent, NameOf(integrationEvent), messageId);

    public static async Task HandleAsync(AutheoWebApplicationFactory factory, IntegrationEvent integrationEvent)
    {
        await PublishAsync(factory, integrationEvent);
        await WaitForDrainAsync(factory);
    }

    public static async Task WaitForDrainAsync(AutheoWebApplicationFactory factory)
    {
        var marker = Joined(Guid.NewGuid(), 999_001, At(1));
        await PublishAsync(factory, marker);
        await WaitForInboxRowAsync(factory.ConnectionString, marker.EventId, TimeSpan.FromSeconds(30));
        await Task.Delay(300);
    }

    public static async Task WaitForInboxRowAsync(string connectionString, Guid eventId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!await InboxRowExistsAsync(connectionString, eventId))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException($"No inbox row for event {eventId} within {timeout}.");
            await Task.Delay(100);
        }
    }

    public static async Task<bool> InboxRowExistsAsync(string connectionString, Guid eventId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM processed_integration_events WHERE event_id = @E AND consumer = @C)",
            connection);
        command.Parameters.AddWithValue("E", eventId);
        command.Parameters.AddWithValue("C", Consumer);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
}
