using Application.Shared.Events;

namespace Application.Shared.Interfaces;

public interface IRabbitMqPublisher
{
    Task PublishPaymentProcessedAsync(PaymentProcessedEvent @event, CancellationToken ct = default);
}
