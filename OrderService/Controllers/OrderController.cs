using Microsoft.AspNetCore.Mvc;
using OrderService.Models;
using OrderService.Repositories;
using Microsoft.AspNetCore.SignalR;
using OrderService.Hubs;
using System.Text.Json;

namespace OrderService.Controllers;

[ApiController]
[Route("[controller]")]
public class OrdersController : ControllerBase
{
    private readonly OrderRepository _orderRepository;
    private readonly OutboxRepository _outboxRepository;
    private readonly IHubContext<OrderStatusHub> _hubContext;
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(
        OrderRepository orderRepository,
        OutboxRepository outboxRepository,
        IHubContext<OrderStatusHub> hubContext,
        ILogger<OrdersController> logger)
    {
        _orderRepository = orderRepository;
        _outboxRepository = outboxRepository;
        _hubContext = hubContext;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderDto dto)
    {
        _logger.LogInformation("Creating order for user {UserId}", dto.UserId);
        
        if (dto.UserId == Guid.Empty || dto.Amount <= 0)
        {
            _logger.LogWarning("Invalid order request: {@Dto}", dto);
            return BadRequest(new { error = "Invalid input. UserId must be valid GUID and Amount must be positive." });
        }

        var order = new Order
        {
            Id = Guid.NewGuid(),
            UserId = dto.UserId,
            Amount = dto.Amount,
            Status = OrderStatus.PaymentPending, // Сразу ставим в ожидание оплаты
            CreatedAt = DateTime.UtcNow
        };

        try
        {
            using var scope = HttpContext.RequestServices.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
            await using var tx = await dbContext.Database.BeginTransactionAsync();
            
            await _orderRepository.AddAsync(order);
            
            // Отправляем событие "OrderCreated" в outbox
            await _outboxRepository.AddAsync(new OutboxMessage
            {
                Id = Guid.NewGuid(),
                EventType = "OrderCreated",
                Payload = JsonSerializer.Serialize(new 
                { 
                    orderId = order.Id, 
                    userId = order.UserId, 
                    amount = order.Amount,
                    status = order.Status.ToString(),
                    createdAt = order.CreatedAt
                }),
                OccurredAt = DateTime.UtcNow
            });
            
            await tx.CommitAsync();
            _logger.LogInformation("Order {OrderId} created successfully with status {Status}", 
                order.Id, order.Status);

            // Отправляем уведомление через SignalR
            await _hubContext.Clients.Group(order.Id.ToString()).SendAsync(
                "OrderStatusChanged", 
                JsonSerializer.Serialize(new
                {
                    orderId = order.Id,
                    status = order.Status.ToString(),
                    message = "Заказ создан, ожидается оплата",
                    timestamp = DateTime.UtcNow,
                    amount = order.Amount
                }));

            return Ok(new 
            { 
                orderId = order.Id, 
                status = order.Status.ToString(),
                amount = order.Amount,
                createdAt = order.CreatedAt,
                message = "Order created. Payment processing started."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create order for user {UserId}", dto.UserId);
            return StatusCode(500, new { error = "Failed to create order", details = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetOrders([FromQuery] Guid userId)
    {
        _logger.LogInformation("Getting orders for user {UserId}", userId);
        
        if (userId == Guid.Empty)
        {
            return BadRequest(new { error = "UserId is required" });
        }

        try
        {
            var orders = await _orderRepository.GetOrdersByUserIdAsync(userId);
            var result = orders.Select(o => new
            {
                id = o.Id,
                userId = o.UserId,
                amount = o.Amount,
                status = o.Status.ToString(),
                createdAt = o.CreatedAt,
                updatedAt = o.UpdatedAt
            }).ToList();
            
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting orders for user {UserId}", userId);
            return StatusCode(500, new { error = "Error getting orders", details = ex.Message });
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetOrder(Guid id)
    {
        _logger.LogInformation("Getting order {OrderId}", id);
        
        try
        {
            var order = await _orderRepository.GetByIdAsync(id);
            if (order == null)
            {
                _logger.LogWarning("Order {OrderId} not found", id);
                return NotFound(new { error = $"Order {id} not found" });
            }
            
            return Ok(new
            {
                id = order.Id,
                userId = order.UserId,
                amount = order.Amount,
                status = order.Status.ToString(),
                createdAt = order.CreatedAt,
                updatedAt = order.UpdatedAt
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting order {OrderId}", id);
            return StatusCode(500, new { error = "Error getting order", details = ex.Message });
        }
    }

    [HttpGet("status/{status}")]
    public async Task<IActionResult> GetOrdersByStatus([FromQuery] Guid userId, string status)
    {
        _logger.LogInformation("Getting orders for user {UserId} with status {Status}", userId, status);
    
        if (userId == Guid.Empty)
        {
            return BadRequest(new { error = "UserId is required" });
        }
    
        if (!Enum.TryParse<OrderStatus>(status, true, out var statusEnum))
        {
            return BadRequest(new { error = $"Invalid status: {status}" });
        }

        try
        {
            // Получаем все заказы пользователя через репозиторий
            var allOrders = await _orderRepository.GetOrdersByUserIdAsync(userId);
        
            // Фильтруем по статусу
            var filteredOrders = allOrders
                .Where(o => o.Status == statusEnum)
                .Select(o => new
                {
                    id = o.Id,
                    userId = o.UserId,
                    amount = o.Amount,
                    status = o.Status.ToString(),
                    createdAt = o.CreatedAt,
                    updatedAt = o.UpdatedAt
                })
                .ToList();
        
            return Ok(filteredOrders);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting orders by status {Status} for user {UserId}", status, userId);
            return StatusCode(500, new { error = "Internal server error", details = ex.Message });
        }
    }

    [HttpGet("by-status/{status}")]
    public async Task<IActionResult> GetOrdersByStatus(string status)
    {
        try
        {
            // Парсим статус
            if (!Enum.TryParse<OrderStatus>(status, true, out var statusEnum))
            {
                return BadRequest(new { error = $"Invalid status: {status}" });
            }
        
            // Получаем заказы с этим статусом
            var orders = await _orderRepository.GetOrdersByStatusAsync(statusEnum);
        
            // Проекция для ответа
            var result = orders.Select(o => new
            {
                id = o.Id,
                userId = o.UserId,
                amount = o.Amount,
                createdAt = o.CreatedAt
            }).ToList();
        
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting orders by status {Status}", status);
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    [HttpPut("{id:guid}/status")]
    public async Task<IActionResult> UpdateOrderStatus(Guid id, [FromBody] UpdateStatusDto dto)
    {
        try
        {
            var order = await _orderRepository.GetByIdAsync(id);
            if (order == null)
                return NotFound(new { error = $"Order {id} not found" });

            if (!Enum.TryParse<OrderStatus>(dto.Status, true, out var statusEnum))
                return BadRequest(new { error = $"Invalid status: {dto.Status}" });

            await _orderRepository.UpdateStatusAsync(id, statusEnum);
        
            // Отправляем уведомление через SignalR
            await OrderStatusHub.NotifyOrderStatusChanged(_hubContext, id, statusEnum, "Статус обновлен автоматически");
        
            return Ok(new 
            { 
                success = true,
                orderId = id,
                status = statusEnum.ToString(),
                updatedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating order {OrderId} status", id);
            return StatusCode(500, new { error = "Internal server error", details = ex.Message });
        }
    }
}

public record UpdateStatusDto(string Status);
public record CreateOrderDto(Guid UserId, decimal Amount);