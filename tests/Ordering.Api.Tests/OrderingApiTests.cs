using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Orders;
using Ordering.Infrastructure.Services;

namespace Ordering.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _connectionString = $"Data Source=file:{Guid.NewGuid():N}?mode=memory&cache=shared";
    private readonly SqliteConnection _keepAlive;

    public ApiFactory()
    {
        _keepAlive = new SqliteConnection(_connectionString);
        _keepAlive.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
        => builder.UseSetting("ConnectionStrings:Ordering", _connectionString);

    public InMemoryNotificationSender Notifications => Services.GetRequiredService<InMemoryNotificationSender>();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _keepAlive.Dispose();
    }
}

public sealed class OrderingApiTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public OrderingApiTests() => _client = _factory.CreateClient();

    public void Dispose() => _factory.Dispose();

    private sealed record IdResponse(Guid Id);

    private async Task<HttpResponseMessage> Post(string url, object? body = null, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body ?? new { }) };
        if (idempotencyKey is not null)
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await _client.SendAsync(request);
    }

    private async Task<Guid> RegisterCustomer(string nationalId = "10000000146")
    {
        var response = await Post("/api/customers", new
        {
            fullName = "Ayşe Yılmaz",
            nationalId,
            phone = "0532 123 45 67",
            email = "ayse@example.com",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdResponse>())!.Id;
    }

    private static object OrderBody(Guid customerId) => new
    {
        customerId,
        shippingAddress = new { city = "İstanbul", district = "Kadıköy", street = "Moda Cad. 1", postalCode = "34710" },
        lines = new[]
        {
            new { productCode = "KB-01", productName = "Klavye", unitPrice = 2499.90m, quantity = 1 },
            new { productCode = "MS-02", productName = "Mouse", unitPrice = 799.50m, quantity = 2 },
        },
    };

    private async Task<Guid> PlaceOrder(Guid customerId, string key = "order-1")
    {
        var response = await Post("/api/orders", OrderBody(customerId), key);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdResponse>())!.Id;
    }

    [Fact]
    public async Task Full_order_lifecycle_through_the_api()
    {
        var customerId = await RegisterCustomer();
        var orderId = await PlaceOrder(customerId);

        Assert.Equal(HttpStatusCode.NoContent, (await Post($"/api/orders/{orderId}/pay")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Post($"/api/orders/{orderId}/ship", new { trackingNumber = "YK123" })).StatusCode);

        var order = await _client.GetFromJsonAsync<OrderDetailsDto>($"/api/orders/{orderId}");
        Assert.Equal("Shipped", order!.Status);
        Assert.Equal(4098.90m, order.Total);
        Assert.Equal("YK123", order.TrackingNumber);
        Assert.Equal(2, order.Lines.Count);
        Assert.Equal("Moda Cad. 1, Kadıköy/İstanbul 34710", order.ShippingAddress);
    }

    [Fact]
    public async Task Domain_events_trigger_notifications_after_commit()
    {
        var customerId = await RegisterCustomer();
        await PlaceOrder(customerId);

        var sent = _factory.Notifications.Sent.ToList();
        Assert.Contains(sent, n => n.Recipient == "ayse@example.com" && n.Message.StartsWith("Hoş geldiniz"));
        Assert.Contains(sent, n => n.Recipient == "ayse@example.com" && n.Message.Contains("4098.90 TRY"));
    }

    [Fact]
    public async Task Invalid_national_id_and_phone_are_rejected_with_validation_problem()
    {
        var response = await Post("/api/customers", new { fullName = "Ali Veli", nationalId = "12345678901", phone = "0212 123 45 67", email = "ali@example.com" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>();
        Assert.Contains("NationalId", problem!.Errors.Keys);
        Assert.Contains("Phone", problem.Errors.Keys);
    }

    [Fact]
    public async Task Duplicate_national_id_returns_409()
    {
        await RegisterCustomer();
        var response = await Post("/api/customers", new { fullName = "Başka Biri", nationalId = "10000000146", phone = "05551112233", email = "b@example.com" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Placing_an_order_requires_an_idempotency_key()
    {
        var customerId = await RegisterCustomer();
        var response = await Post("/api/orders", OrderBody(customerId), idempotencyKey: null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Retrying_place_order_with_the_same_key_does_not_create_a_second_order()
    {
        var customerId = await RegisterCustomer();
        var first = await PlaceOrder(customerId, key: "retry-key");
        var second = await PlaceOrder(customerId, key: "retry-key");

        Assert.Equal(first, second);
        var page = await _client.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}/orders");
        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Business_rule_violations_return_422_with_the_rule_code()
    {
        var customerId = await RegisterCustomer();
        var orderId = await PlaceOrder(customerId);

        var response = await Post($"/api/orders/{orderId}/ship", new { trackingNumber = "YK1" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("order.invalid_status", ((JsonElement)problem!.Extensions["code"]!).GetString());
    }

    [Fact]
    public async Task Unknown_order_returns_404()
        => Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/orders/{Guid.NewGuid()}")).StatusCode);

    [Fact]
    public async Task Customer_orders_are_paged_newest_first()
    {
        var customerId = await RegisterCustomer();
        for (var i = 0; i < 3; i++)
            await PlaceOrder(customerId, key: $"order-{i}");

        var page = await _client.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}/orders?page=1&pageSize=2");

        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, page.GetProperty("items").GetArrayLength());
        Assert.Equal(2, page.GetProperty("totalPages").GetInt32());
        Assert.Equal(3, page.GetProperty("items")[0].GetProperty("itemCount").GetInt32());
    }

    [Fact]
    public async Task Customer_details_mask_the_national_id()
    {
        var customerId = await RegisterCustomer();
        var customer = await _client.GetFromJsonAsync<JsonElement>($"/api/customers/{customerId}");

        Assert.Equal("100******46", customer.GetProperty("nationalIdMasked").GetString());
        Assert.Equal("+905321234567", customer.GetProperty("phone").GetString());
    }
}
