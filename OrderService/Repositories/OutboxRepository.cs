using Microsoft.EntityFrameworkCore;
using OrderService.Models;

namespace OrderService.Repositories;

public class OutboxRepository
{
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public OutboxRepository(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeFactory = serviceScopeFactory;
    }

    public async Task AddAsync(OutboxMessage message)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        context.OutboxMessages.Add(message);
        await context.SaveChangesAsync();
    }

    public async Task<List<OutboxMessage>> GetUndispatchedAsync(int limit = 10)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        return await context.OutboxMessages
            .Where(m => m.DispatchedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(limit)
            .ToListAsync();
    }

    public async Task MarkAsDispatchedAsync(Guid messageId)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        var msg = await context.OutboxMessages.FindAsync(messageId);
        if (msg is not null)
        {
            msg.DispatchedAt = DateTime.UtcNow;
            await context.SaveChangesAsync();
        }
    }
}