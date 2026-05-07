using DemoApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DemoApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OrdersController(OrderService orderService) : ControllerBase
{
    /// <summary>Create a new order. Triggers a multi-span trace: payment + inventory.</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest req)
    {
        if (req.Quantity <= 0)
            return BadRequest("Quantity must be positive");

        var order = await orderService.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = order.Id }, order);
    }

    /// <summary>Get an order by ID.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var order = await orderService.GetByIdAsync(id);
        return order is null ? NotFound() : Ok(order);
    }

    /// <summary>List all orders (most recent first).</summary>
    [HttpGet]
    public IActionResult GetAll()
    {
        return Ok(orderService.GetAll());
    }
}
