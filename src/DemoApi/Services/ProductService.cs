using System.Diagnostics;
using DemoApi.Telemetry;

namespace DemoApi.Services;

public record Product(int Id, string Name, string Category, decimal Price, int Stock);

public class ProductService(ILogger<ProductService> logger)
{
    private static readonly List<Product> Products =
    [
        new(1, "Laptop",      "Electronics", 999.99m,  50),
        new(2, "Desk Chair",  "Furniture",   299.99m,  120),
        new(3, "Coffee Maker","Appliances",  79.99m,   200),
        new(4, "Monitor",     "Electronics", 499.99m,  75),
        new(5, "Keyboard",    "Electronics", 149.99m,  300),
        new(6, "Standing Desk","Furniture",  649.99m,  30),
        new(7, "Headphones",  "Electronics", 199.99m,  150),
        new(8, "Webcam",      "Electronics", 89.99m,   180),
    ];

    public async Task<IEnumerable<Product>> GetAllAsync(string? category = null)
    {
        var sw = Stopwatch.StartNew();
        using var activity = AppTelemetry.ActivitySource.StartActivity("ProductService.GetAll");
        activity?.SetTag("filter.category", category ?? "none");

        await Task.Delay(Random.Shared.Next(5, 60));

        var result = category is null
            ? Products
            : Products.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

        var list = result.ToList();
        activity?.SetTag("result.count", list.Count);

        sw.Stop();
        AppTelemetry.ProductQueryDuration.Record(sw.Elapsed.TotalMilliseconds,
            new TagList { { "operation", "list" }, { "category", category ?? "all" } });

        logger.LogInformation("Listed {Count} products (category={Category})", list.Count, category ?? "all");
        return list;
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        var sw = Stopwatch.StartNew();
        using var activity = AppTelemetry.ActivitySource.StartActivity("ProductService.GetById");
        activity?.SetTag("product.id", id);

        await Task.Delay(Random.Shared.Next(5, 40));

        var product = Products.FirstOrDefault(p => p.Id == id);
        activity?.SetTag("product.found", product is not null);

        sw.Stop();
        AppTelemetry.ProductQueryDuration.Record(sw.Elapsed.TotalMilliseconds,
            new TagList { { "operation", "get_by_id" } });

        if (product is null)
            logger.LogWarning("Product {Id} not found", id);
        else
            logger.LogInformation("Fetched product {Id} ({Name})", id, product.Name);

        return product;
    }
}
