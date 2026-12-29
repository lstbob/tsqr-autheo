using System.Text.Json;
using RabbitMQ.Client;
using TSQR.Common.Messaging;

namespace TSQR.Autheo.IntegrationTests;

public sealed record BrokerSettings(string Host, int Port, string User, string Password)
{
    public const string ExchangeName = "tsqr.integration-events";
    public const string QueueName = "tsqr-autheo.integration-events";

    public const string DeadLetterQueueName = QueueName + ".dlq";

    public async Task<uint> DeadLetterCountAsync()
    {
        await using var connection = await CreateFactory().CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        var queue = await channel.QueueDeclarePassiveAsync(DeadLetterQueueName);
        return queue.MessageCount;
    }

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

    public async Task BindProbeQueueAsync(string queue, string eventName)
    {
        await using var connection = await CreateFactory().CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(ExchangeName, ExchangeType.Topic, durable: true);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync(queue, ExchangeName, eventName);
    }

    public async Task<ReceivedMessage?> ReceiveAsync(string queue, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        await using var connection = await CreateFactory().CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        while (DateTime.UtcNow < deadline)
        {
            var result = await channel.BasicGetAsync(queue, autoAck: true);
            if (result is not null)
                return new ReceivedMessage(
                    result.BasicProperties.MessageId,
                    result.BasicProperties.Type,
                    result.RoutingKey,
                    System.Text.Encoding.UTF8.GetString(result.Body.ToArray()));
            await Task.Delay(250);
        }

        return null;
    }
}

public sealed record ReceivedMessage(string? MessageId, string? Type, string RoutingKey, string Body);
