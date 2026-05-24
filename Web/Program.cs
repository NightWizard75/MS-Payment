using Infrastructure;
using Application.Features.Payments.ProcessPayment;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMediatR(cfg => 
    cfg.RegisterServicesFromAssembly(typeof(ProcessPaymentHandler).Assembly));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddControllers();

var app = builder.Build();
app.MapControllers();

app.UseHttpMetrics();  // Автоматические метрики: запросы, статусы, длительность
app.MapMetrics();      // Эндпоинт /metrics для Prometheus

app.Run();
