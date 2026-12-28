using System.Text.Json;
using RabbitMQ.Client;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

public sealed record BrokerSettings(string Host, int Port, string User, string Password)
{
    public const string ExchangeName = "tsqr.integration-events";
    public const string QueueName = "tsqr-autheo.integration-events";

    private ConnectionFactory CreateFactory() => new()
    {
        HostName = Host,
        Port = Port,
        UserName = User,
        Password = Password,
    };

    public async Task WaitForConsumerQueueAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            try
            {
                await using var connection = await CreateFactory().CreateConnectionAsync();
                await using var channel = await connection.CreateChannelAsync();
                await channel.QueueDeclarePassiveAsync(QueueName);
                break;
            }
            catch (Exception) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(250);
            }
        }

        await Task.Delay(1000);
    }

    public async Task PublishAsync(IntegrationEvent integrationEvent, string eventName, Guid? messageId = null)
    {
        await using var connection = await CreateFactory().CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(ExchangeName, ExchangeType.Topic, durable: true);
        var properties = new BasicProperties
        {
            MessageId = (messageId ?? integrationEvent.EventId).ToString(),
            Type = eventName,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
        };
        var body = JsonSerializer.SerializeToUtf8Bytes(
            integrationEvent, integrationEvent.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await channel.BasicPublishAsync(ExchangeName, eventName, mandatory: false, properties, body);
    }
}
