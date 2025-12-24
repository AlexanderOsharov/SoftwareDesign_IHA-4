using Microsoft.EntityFrameworkCore;
using OrderService.Models;

namespace OrderService.Repositories;

public class OrderRepository
{
    private readonly OrderDbContext _context;
    private readonly ILogger<OrderRepository> _logger;

    public OrderRepository(OrderDbContext context, ILogger<OrderRepository> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<Order?> GetByIdAsync(Guid id)
    {
        try
        {
            return await _context.Orders.FindAsync(id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting order by ID {OrderId}", id);
            throw;
        }
    }

    public async Task<List<Order>> GetOrdersByUserIdAsync(Guid userId)
    {
        try
        {
            return await _context.Orders
                .Where(o => o.UserId == userId)
                .OrderByDescending(o => o.CreatedAt)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting orders for user {UserId}", userId);
            throw;
        }
    }

    public async Task<Order> AddAsync(Order order)
    {
        try
        {
            _context.Orders.Add(order);
            await _context.SaveChangesAsync();
            _logger.LogInformation("Order {OrderId} saved to database", order.Id);
            return order;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving order {OrderId}", order.Id);
            throw;
        }
    }

    public async Task UpdateStatusAsync(Guid orderId, OrderStatus status)
    {
        try
        {
            var order = await _context.Orders.FindAsync(orderId);
            if (order != null)
            {
                order.Status = status;
                order.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                _logger.LogInformation("Order {OrderId} status updated to {Status}", orderId, status);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating order {OrderId} status", orderId);
            throw;
        }
    }

    public async Task<List<Order>> GetOrdersByStatusAsync(OrderStatus status)
    {
        return await _context.Orders
            .Where(o => o.Status == status)
            .OrderBy(o => o.CreatedAt)
            .ToListAsync();
    }
}