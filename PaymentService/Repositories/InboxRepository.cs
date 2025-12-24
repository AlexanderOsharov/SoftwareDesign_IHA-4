using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Models;

namespace PaymentService.Repositories;

public class InboxRepository(IServiceScopeFactory serviceScopeFactory)
{
    public async Task<bool> MarkAsProcessedAsync(string messageId, string eventType, string payload)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        
        try
        {
            context.InboxMessages.Add(new InboxMessage
            {
                Id = Guid.NewGuid(),
                MessageId = messageId,
                EventType = eventType,
                Payload = payload,
                ProcessedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            // ON CONFLICT -> уже обработано
            return false;
        }
    }

    public async Task<bool> IsAlreadyProcessedAsync(string messageId)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        // Сравниваем строки с MessageId
        return await context.InboxMessages.AnyAsync(i => i.MessageId == messageId);
    }
}