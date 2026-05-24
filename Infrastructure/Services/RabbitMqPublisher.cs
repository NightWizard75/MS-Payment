using System.Text;
using System.Text.Json;
using Application.Shared.Events;
using Application.Shared.Interfaces;
using Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Infrastructure.Services;

public class RabbitMqPublisher(
    IOptions<RabbitMQSettings> settingsOptions,
    ILogger<RabbitMqPublisher> logger)
    : IRabbitMqPublisher
{
    private readonly RabbitMQSettings _settings = settingsOptions.Value;

    public async Task PublishPaymentProcessedAsync(PaymentProcessedEvent @event, CancellationToken ct = default)
    {
        await PublishAsync("payment.processed", @event, @event.CorrelationId, ct);
        logger.LogInformation("Опубликовано PaymentProcessed: OrderId={OrderId}, Success={Success}", 
            @event.OrderId, @event.Success);
    }

    private async Task PublishAsync<T>(string routingKey, T @event, string correlationId, CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = _settings.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password,
            VirtualHost = _settings.VirtualHost
        };

        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.ExchangeDeclareAsync(
            exchange: _settings.ExchangeName,
            type: _settings.ExchangeType,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(@event));
        var properties = new BasicProperties
        {
            DeliveryMode = DeliveryModes.Persistent,
            CorrelationId = correlationId,
            Headers = new Dictionary<string, object?>
            {
                ["event_type"] = typeof(T).Name,
                ["correlation_id"] = correlationId
            }
        };

        await channel.BasicPublishAsync(
            exchange: _settings.ExchangeName,
            routingKey: routingKey,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: ct);
    }
}
