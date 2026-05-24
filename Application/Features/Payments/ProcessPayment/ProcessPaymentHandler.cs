using Application.Shared.Events;
using Application.Shared.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace Application.Features.Payments.ProcessPayment;

public class ProcessPaymentHandler(
    IRabbitMqPublisher publisher,
    ILogger<ProcessPaymentHandler> logger)
    : IRequestHandler<PaymentRequestedEvent>
{
    private static readonly Random Random = new();

    public async Task Handle(PaymentRequestedEvent request, CancellationToken ct)
    {
        logger.LogInformation("Начата обработка оплаты: OrderId={OrderId}, Amount={Amount}", 
            request.OrderId, request.AmountInKopecks);

        // Имитация работы платёжного шлюза
        await Task.Delay(TimeSpan.FromSeconds(15), ct);

        // 80% успех, 20% отказ
        var success = Random.Next(1, 100) <= 80;
        var errorMessage = success ? null : "Имитация отказа банка: недостаточно средств или таймаут шлюза";

        logger.LogInformation("Оплата {Result}: OrderId={OrderId}", 
            success ? "успешна" : "отклонена", request.OrderId);

        var resultEvent = new PaymentProcessedEvent(
            OrderId: request.OrderId,
            Success: success,
            ErrorMessage: errorMessage,
            CorrelationId: request.CorrelationId
        );

        await publisher.PublishPaymentProcessedAsync(resultEvent, ct);
    }
}
