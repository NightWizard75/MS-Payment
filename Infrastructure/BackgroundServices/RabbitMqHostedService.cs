using System.Text;
using System.Text.Json;
using Application.Shared.Events;
using Infrastructure.Options;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace Infrastructure.BackgroundServices;

public class RabbitMqHostedService(
    IServiceProvider serviceProvider,
    ILogger<RabbitMqHostedService> logger,
    IOptions<RabbitMQSettings> settingsOptions)
    : BackgroundService
{
    private readonly IServiceProvider _serviceProvider = serviceProvider;
    private readonly RabbitMQSettings _settings = settingsOptions.Value;
    private readonly string[] _queueNames = ["payment-service.payment-requested"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("RabbitMqHostedService запущен. Очереди: {Queues}", string.Join(", ", _queueNames));

        const int maxRetries = 10;
        var retryDelay = TimeSpan.FromSeconds(5);

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                await InitializeRabbitMqAsync(stoppingToken);
                logger.LogInformation("Успешное подключение к RabbitMQ");
                break;
            }
            catch (BrokerUnreachableException ex) when (attempt < maxRetries)
            {
                logger.LogWarning(ex, "Не удалось подключиться к RabbitMQ (попытка {Attempt}/{MaxRetries}). Повтор через {Delay} сек...", 
                    attempt, maxRetries, retryDelay.TotalSeconds);
                try { await Task.Delay(retryDelay, stoppingToken); } catch (OperationCanceledException) { break; }
            }
            catch (Exception ex) when (attempt == maxRetries)
            {
                logger.LogError(ex, "Не удалось подключиться к RabbitMQ после {MaxRetries} попыток.", maxRetries);
                return;
            }
        }

        if (!stoppingToken.IsCancellationRequested)
            await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task InitializeRabbitMqAsync(CancellationToken ct)
    {
        var factory = new ConnectionFactory
        {
            HostName = _settings.HostName,
            Port = _settings.Port,
            UserName = _settings.UserName,
            Password = _settings.Password,
            VirtualHost = _settings.VirtualHost
        };

        var connection = await factory.CreateConnectionAsync(ct);
        var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        await channel.ExchangeDeclareAsync(
            exchange: _settings.ExchangeName,
            type: _settings.ExchangeType,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        foreach (var queueName in _queueNames)
        {
            await channel.QueueDeclareAsync(queue: queueName, durable: true, exclusive: false, autoDelete: false, arguments: null, cancellationToken: ct);
            await channel.QueueBindAsync(queue: queueName, exchange: _settings.ExchangeName, routingKey: "payment.requested", arguments: null, cancellationToken: ct);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (model, ea) => await HandleMessageAsync(channel, ea, ct);
            await channel.BasicConsumeAsync(queue: queueName, autoAck: false, consumer: consumer, cancellationToken: ct);

            logger.LogInformation("Подписан на очередь: {Queue}", queueName);
        }
    }

    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        var correlationId = ea.BasicProperties.CorrelationId ?? Guid.NewGuid().ToString("N");
        var body = Encoding.UTF8.GetString(ea.Body.ToArray());

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

            var paymentRequested = JsonSerializer.Deserialize<PaymentRequestedEvent>(body);
            if (paymentRequested != null)
                await mediator.Send(paymentRequested, ct);

            await channel.BasicAckAsync(ea.DeliveryTag, false, ct);
            logger.LogDebug("Обработано: CorrelationId={CorrId}", correlationId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ошибка обработки: CorrelationId={CorrId}", correlationId);
            await channel.BasicNackAsync(ea.DeliveryTag, false, true, ct);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("RabbitMqHostedService останавливается...");
        await base.StopAsync(cancellationToken);
    }
}
