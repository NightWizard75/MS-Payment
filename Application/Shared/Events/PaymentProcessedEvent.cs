namespace Application.Shared.Events;

public record PaymentProcessedEvent(
    Guid OrderId,
    bool Success,
    string? ErrorMessage,
    string CorrelationId);
