using Ordering.Api.Endpoints;
using Ordering.Api.Infrastructure;
using Ordering.Application;
using Ordering.Infrastructure;
using Ordering.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration.GetConnectionString("Ordering") ?? "Data Source=ordering.db");

builder.Services.AddIdempotency(o => o.Expiration = TimeSpan.FromHours(24));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ExceptionToProblemHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<OrderingDbContext>().Database.EnsureCreated();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseIdempotency();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapHealthChecks("/health");
app.MapCustomerEndpoints();
app.MapOrderEndpoints();

app.Run();

public partial class Program;
