using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace DemoApi.Telemetry;

public static class AppTelemetry
{
    public const string ServiceName = "demo-api";
    public const string ServiceVersion = "1.0.0";

    public static readonly ActivitySource ActivitySource = new(ServiceName, ServiceVersion);

    private static readonly Meter Meter = new(ServiceName, ServiceVersion);

    // Counters
    public static readonly Counter<long> OrdersCreated =
        Meter.CreateCounter<long>("orders.created", description: "Total orders created");

    public static readonly Counter<long> SimulatedErrors =
        Meter.CreateCounter<long>("simulated.errors", description: "Intentionally triggered errors");

    // Histograms
    public static readonly Histogram<double> ProductQueryDuration =
        Meter.CreateHistogram<double>("product.query.duration", unit: "ms", description: "Product query duration");

    // Observable gauges (polled)
    private static int _activeOrders;
    public static void IncrementActiveOrders() => Interlocked.Increment(ref _activeOrders);
    public static void DecrementActiveOrders() => Interlocked.Decrement(ref _activeOrders);

    static AppTelemetry()
    {
        Meter.CreateObservableGauge("orders.active",
            () => _activeOrders,
            description: "Currently in-flight active orders");
    }
}
