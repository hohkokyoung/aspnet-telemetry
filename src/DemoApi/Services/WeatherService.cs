using System.Diagnostics;
using DemoApi.Telemetry;

namespace DemoApi.Services;

public record WeatherForecast(DateOnly Date, int TemperatureC, string Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}

public class WeatherService(ILogger<WeatherService> logger)
{
    private static readonly string[] Summaries =
    [
        "Freezing", "Bracing", "Chilly", "Cool", "Mild",
        "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
    ];

    public async Task<IEnumerable<WeatherForecast>> GetForecastAsync(int days = 5)
    {
        using var activity = AppTelemetry.ActivitySource.StartActivity("WeatherService.GetForecast");
        activity?.SetTag("forecast.days", days);

        // Simulate variable IO latency
        var delay = Random.Shared.Next(10, 120);
        activity?.SetTag("simulated.delay_ms", delay);
        await Task.Delay(delay);

        var forecasts = Enumerable.Range(1, days).Select(i => new WeatherForecast(
            DateOnly.FromDateTime(DateTime.Now.AddDays(i)),
            Random.Shared.Next(-20, 55),
            Summaries[Random.Shared.Next(Summaries.Length)]
        )).ToArray();

        activity?.SetTag("forecast.count", forecasts.Length);
        logger.LogInformation("Generated {Count} day forecast with {Delay}ms latency", days, delay);

        return forecasts;
    }
}
