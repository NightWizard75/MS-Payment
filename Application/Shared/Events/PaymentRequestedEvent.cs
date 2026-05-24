using MediatR;

namespace Application.Shared.Events;

public record PaymentRequestedEvent(
    Guid OrderId,
    long AmountInKopecks,
    string CorrelationId) : IRequest;
