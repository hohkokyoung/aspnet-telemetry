using System.Diagnostics;
using DemoApi.Telemetry;
using Microsoft.AspNetCore.Mvc;

namespace DemoApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SimulationController(ILogger<SimulationController> logger) : ControllerBase
{
    /// <summary>
    /// Respond after a fixed or random delay. Good for testing latency histograms.
    /// </summary>
    [HttpGet("slow")]
    public async Task<IActionResult> Slow([FromQuery] int ms = 0)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("Simulation.Slow");

        var delay = ms > 0 ? ms : Random.Shared.Next(500, 3000);
        activity?.SetTag("delay_ms", delay);

        logger.LogInformation("Slow endpoint sleeping {Delay}ms", delay);
        await Task.Delay(delay);

        return Ok(new { message = "Done", slept_ms = delay });
    }

    /// <summary>
    /// Always returns 500. Use to spike your error rate counter in Grafana.
    /// </summary>
    [HttpGet("error")]
    public IActionResult Error([FromQuery] string? message = null)
    {
        AppTelemetry.SimulatedErrors.Add(1, new TagList { { "endpoint", "error" } });
        var msg = message ?? "Simulated error for observability testing";

        logger.LogError("Simulated error triggered: {Message}", msg);
        return StatusCode(500, new { error = msg });
    }

    /// <summary>
    /// Randomly succeeds or fails (50/50 by default, configurable with failPercent 0-100).
    /// Good for generating mixed success/error traffic.
    /// </summary>
    [HttpGet("flaky")]
    public async Task<IActionResult> Flaky([FromQuery] int failPercent = 50)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("Simulation.Flaky");
        activity?.SetTag("fail_percent", failPercent);

        await Task.Delay(Random.Shared.Next(10, 200));

        if (Random.Shared.Next(100) < failPercent)
        {
            AppTelemetry.SimulatedErrors.Add(1, new TagList { { "endpoint", "flaky" } });
            logger.LogWarning("Flaky endpoint returned error (failPercent={FailPercent})", failPercent);
            return StatusCode(503, new { error = "Flaky service unavailable", failPercent });
        }

        logger.LogInformation("Flaky endpoint succeeded (failPercent={FailPercent})", failPercent);
        return Ok(new { message = "Flaky endpoint succeeded", failPercent });
    }

    /// <summary>
    /// Allocates memory then releases it — shows GC pressure spikes in runtime metrics.
    /// </summary>
    [HttpGet("memory-spike")]
    public IActionResult MemorySpike([FromQuery] int mb = 50)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("Simulation.MemorySpike");
        mb = Math.Clamp(mb, 1, 500);
        activity?.SetTag("spike_mb", mb);

        logger.LogWarning("Allocating {Mb}MB memory spike", mb);

        var buffer = new byte[mb * 1024 * 1024];
        Array.Fill(buffer, (byte)1);
        var checksum = buffer.Length; // keep reference alive briefly
        buffer = null;

        GC.Collect();
        return Ok(new { message = $"Allocated and released {mb}MB", checksum });
    }

    /// <summary>
    /// Fires N concurrent requests internally via HttpClient — creates fan-out traces.
    /// </summary>
    [HttpGet("fan-out")]
    public async Task<IActionResult> FanOut(
        [FromQuery] int count = 5,
        [FromServices] IHttpClientFactory httpClientFactory = null!)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("Simulation.FanOut");
        activity?.SetTag("fan_out.count", count);
        count = Math.Clamp(count, 1, 20);

        var client = httpClientFactory.CreateClient("self");
        var baseUrl = $"{Request.Scheme}://{Request.Host}";

        logger.LogInformation("Fan-out: firing {Count} parallel weather requests", count);

        var tasks = Enumerable.Range(0, count).Select(_ =>
            client.GetAsync($"{baseUrl}/api/weather?days=3"));

        var responses = await Task.WhenAll(tasks);
        var statuses = responses.Select(r => (int)r.StatusCode).ToArray();

        return Ok(new { fan_out_count = count, statuses });
    }

    /// <summary>
    /// Mimics a real-world endpoint that is RANDOMLY heavy.
    /// 30% of calls hit a slow path (multiple sequential DB-like queries, 2-6s total).
    /// 70% of calls return fast (under 100ms).
    /// Use this to find the slow traces in Tempo as if debugging a real project.
    /// </summary>
    [HttpGet("report")]
    public async Task<IActionResult> Report([FromQuery] int userId = 1)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("Report.Generate");
        activity?.SetTag("user.id", userId);

        // Step 1: always fetch user profile (fast)
        await FakeDbQueryAsync("user_profile", 10, 40);

        // Step 2: always fetch recent orders (fast)
        await FakeDbQueryAsync("recent_orders", 20, 60);

        // Step 3: 30% chance of hitting the heavy path
        var isHeavy = Random.Shared.Next(100) < 30;
        activity?.SetTag("report.heavy_path", isHeavy);

        if (isHeavy)
        {
            logger.LogWarning("Report for user {UserId} hit heavy path", userId);

            // Simulate N sequential slow queries (the kind that kills production)
            await FakeDbQueryAsync("order_history_full", 500, 1500);
            await FakeDbQueryAsync("inventory_cross_check", 400, 1200);
            await FakeDbQueryAsync("pricing_recalculation", 300, 900);
            await FakeDbQueryAsync("recommendation_engine", 600, 1800);
        }
        else
        {
            logger.LogInformation("Report for user {UserId} took fast path", userId);
        }

        return Ok(new
        {
            userId,
            reportGeneratedAt = DateTime.UtcNow,
            heavyPath = isHeavy,
            sections = new[] { "profile", "orders", isHeavy ? "full_history" : "summary" }
        });
    }

    private async Task FakeDbQueryAsync(string queryName, int minMs, int maxMs)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity($"DB.{queryName}");
        var delay = Random.Shared.Next(minMs, maxMs);
        activity?.SetTag("db.query", queryName);
        activity?.SetTag("db.duration_ms", delay);
        await Task.Delay(delay);
    }

    /// <summary>Returns health info.</summary>
    [HttpGet("/health")]
    public IActionResult Health()
    {
        return Ok(new
        {
            status = "healthy",
            timestamp = DateTime.UtcNow,
            service = AppTelemetry.ServiceName,
            version = AppTelemetry.ServiceVersion
        });
    }
}
