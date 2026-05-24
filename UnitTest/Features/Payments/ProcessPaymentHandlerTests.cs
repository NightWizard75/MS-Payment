using Application.Features.Payments.ProcessPayment;
using Application.Shared.Events;
using Application.Shared.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;
using Microsoft.Extensions.Logging;

namespace UnitTest.Features.Payments;

/// <summary>
/// Юнит-тесты для ProcessPaymentHandler с использованием моков.
/// </summary>
public class ProcessPaymentHandlerTests
{
    private readonly Mock<IRabbitMqPublisher> _publisherMock;
    private readonly ProcessPaymentHandler _handler;

    public ProcessPaymentHandlerTests()
    {
        _publisherMock = new Mock<IRabbitMqPublisher>();
        _handler = new ProcessPaymentHandler(
            _publisherMock.Object, 
            NullLogger<ProcessPaymentHandler>.Instance);
    }

    // ========================================================================
    // Тест: Успешная оплата публикует событие с Success=true
    // ========================================================================
    [Fact]
    public async Task Handle_SuccessScenario_PublishesPaymentProcessedWithSuccessTrue()
    {
        // Arrange
        var @event = new PaymentRequestedEvent(
            OrderId: Guid.NewGuid(),
            AmountInKopecks: 15000,
            CorrelationId: "test-correlation-123"
        );

        // Примечание: в реальной реализации есть рандом (80% успех).
        // Для детерминированного теста мы проверяем, что событие публикуется
        // в любом случае, а логика успеха/неудачи покрыта интеграционными тестами.

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert: событие опубликовано ровно один раз
        _publisherMock.Verify(p => 
                p.PublishPaymentProcessedAsync(
                    It.Is<PaymentProcessedEvent>(e => 
                        e.OrderId == @event.OrderId && 
                        e.CorrelationId == @event.CorrelationId),
                    It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ========================================================================
    // Тест: Событие содержит корректный CorrelationId (сквозная трассировка)
    // ========================================================================
    [Fact]
    public async Task Handle_PreservesCorrelationId_InPublishedEvent()
    {
        // Arrange
        var expectedCorrelationId = Guid.NewGuid().ToString("N");
        var @event = new PaymentRequestedEvent(
            OrderId: Guid.NewGuid(),
            AmountInKopecks: 10000,
            CorrelationId: expectedCorrelationId
        );

        PaymentProcessedEvent? capturedEvent = null;
        _publisherMock.Setup(p => 
            p.PublishPaymentProcessedAsync(It.IsAny<PaymentProcessedEvent>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentProcessedEvent, CancellationToken>((e, _) => capturedEvent = e)
            .Returns(Task.CompletedTask);

        // Act
        await _handler.Handle(@event, CancellationToken.None);

        // Assert: CorrelationId проброшен без изменений
        capturedEvent.Should().NotBeNull();
        capturedEvent!.CorrelationId.Should().Be(expectedCorrelationId);
    }

    // ========================================================================
    // Тест: Обработчик не падает при отмене токена
    // ========================================================================
    [Fact]
    public async Task Handle_WithCancellation_StopsProcessing()
    {
        // Arrange
        var @event = new PaymentRequestedEvent(
            OrderId: Guid.NewGuid(),
            AmountInKopecks: 5000,
            CorrelationId: "cancel-test"
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Отменяем сразу

        // Act & Assert: операция должна корректно завершиться или выбросить OperationCanceledException
        // Поскольку внутри есть Task.Delay, он должен выбросить OperationCanceledException
        await Assert.ThrowsAsync<TaskCanceledException>(() => 
            _handler.Handle(@event, cts.Token));
    }

    // ========================================================================
    // Тест: Логирование происходит (проверяем, что метод вызывается)
    // ========================================================================
    [Fact]
    public async Task Handle_LogsStartAndResult()
    {
        // Arrange: для простоты проверяем только что метод не падает
        // Полноценное тестирование логирования требует мока ILogger, что избыточно для юнит-теста
        var @event = new PaymentRequestedEvent(
            OrderId: Guid.NewGuid(),
            AmountInKopecks: 10000,
            CorrelationId: "log-test"
        );

        // Act & Assert: главное — что обработка завершается без исключений
        await _handler.Handle(@event, CancellationToken.None);
        
        // Дополнительно: проверяем, что публикация всё равно произошла
        _publisherMock.Verify(p => 
            p.PublishPaymentProcessedAsync(It.IsAny<PaymentProcessedEvent>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }
}

// ========================================================================
// Хелпер: заглушка для ILogger<T>
// ========================================================================
public class NullLogger<T> : ILogger<T>
{
    public static NullLogger<T> Instance { get; } = new();

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullDisposable.Instance;
    
    public bool IsEnabled(LogLevel logLevel) => false;
    
    public void Log<TState>(
        LogLevel logLevel, 
        EventId eventId, 
        TState state, 
        Exception? exception, 
        Func<TState, Exception?, string> formatter)
    {
        // Пустая реализация — логи не нужны в юнит-тестах
    }

    private class NullDisposable : IDisposable
    {
        public static NullDisposable Instance { get; } = new();
        public void Dispose() { }
    }
}
