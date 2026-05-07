using System.Diagnostics;
using DemoApi.Telemetry;

namespace DemoApi.Services;

public record CreateOrderRequest(int ProductId, int Quantity, string CustomerEmail);
public record Order(Guid Id, int ProductId, int Quantity, string CustomerEmail, string Status, DateTime CreatedAt);

public class OrderService(ILogger<OrderService> logger)
{
    private static readonly Dictionary<Guid, Order> Orders = [];

    public async Task<Order> CreateAsync(CreateOrderRequest req)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("OrderService.Create");
        activity?.SetTag("order.product_id", req.ProductId);
        activity?.SetTag("order.quantity", req.Quantity);

        AppTelemetry.IncrementActiveOrders();
        try
        {
            // Simulate order processing pipeline
            await ProcessPaymentAsync(req);
            await ReserveInventoryAsync(req.ProductId, req.Quantity);

            var order = new Order(
                Guid.NewGuid(), req.ProductId, req.Quantity,
                req.CustomerEmail, "Confirmed", DateTime.UtcNow);

            Orders[order.Id] = order;
            AppTelemetry.OrdersCreated.Add(1,
                new TagList { { "product_id", req.ProductId }, { "status", "confirmed" } });

            activity?.SetTag("order.id", order.Id.ToString());
            activity?.SetTag("order.status", order.Status);

            logger.LogInformation("Order {OrderId} created for product {ProductId} x{Qty}",
                order.Id, req.ProductId, req.Quantity);

            return order;
        }
        finally
        {
            AppTelemetry.DecrementActiveOrders();
        }
    }

    public async Task<Order?> GetByIdAsync(Guid id)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("OrderService.GetById");
        activity?.SetTag("order.id", id.ToString());

        await Task.Delay(Random.Shared.Next(5, 25));

        Orders.TryGetValue(id, out var order);
        activity?.SetTag("order.found", order is not null);
        return order;
    }

    public IEnumerable<Order> GetAll() => Orders.Values.OrderByDescending(o => o.CreatedAt);

    private async Task ProcessPaymentAsync(CreateOrderRequest req)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("OrderService.ProcessPayment");
        activity?.SetTag("payment.email", req.CustomerEmail);

        await Task.Delay(Random.Shared.Next(30, 100));
        logger.LogInformation("Payment processed for {Email}", req.CustomerEmail);
    }

    private async Task ReserveInventoryAsync(int productId, int quantity)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("OrderService.ReserveInventory");
        activity?.SetTag("inventory.product_id", productId);
        activity?.SetTag("inventory.quantity", quantity);

        await Task.Delay(Random.Shared.Next(10, 50));
        logger.LogInformation("Inventory reserved: product {ProductId} x{Qty}", productId, quantity);
    }
}
