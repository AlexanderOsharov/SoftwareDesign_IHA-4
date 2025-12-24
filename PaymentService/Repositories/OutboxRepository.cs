using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Models;

namespace PaymentService.Repositories;

public class OutboxRepository(IServiceScopeFactory serviceScopeFactory)
{
    public async Task AddAsync(OutboxMessage message)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        context.OutboxMessages.Add(message);
        await context.SaveChangesAsync();
    }

    public async Task<List<OutboxMessage>> GetUndispatchedAsync(int limit = 10)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        return await context.OutboxMessages
            .Where(m => m.DispatchedAt == null)
            .OrderBy(m => m.OccurredAt)
            .Take(limit)
            .ToListAsync();
    }

    public async Task MarkAsDispatchedAsync(Guid messageId)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var msg = await context.OutboxMessages.FindAsync(messageId);
        if (msg != null)
        {
            msg.DispatchedAt = DateTime.UtcNow;
            await context.SaveChangesAsync();
        }
    }
}