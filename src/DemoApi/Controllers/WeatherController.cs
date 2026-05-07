using DemoApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DemoApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class WeatherController(WeatherService weatherService) : ControllerBase
{
    /// <summary>Get weather forecast for the next N days (default 5).</summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int days = 5)
    {
        if (days is < 1 or > 14)
            return BadRequest("days must be between 1 and 14");

        var forecast = await weatherService.GetForecastAsync(days);
        return Ok(forecast);
    }
}
