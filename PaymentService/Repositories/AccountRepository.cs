using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Models;

namespace PaymentService.Repositories;

public class AccountRepository(IServiceScopeFactory serviceScopeFactory)
{
    // Инициализация счёта (если не существует)
    public async Task EnsureAccountExistsAsync(Guid userId, decimal initialBalance = 1000m)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        
        if (!await context.Accounts.AnyAsync(a => a.UserId == userId))
        {
            context.Accounts.Add(new Account { UserId = userId, Balance = initialBalance });
            await context.SaveChangesAsync();
        }
    }

    // Получение баланса
    public async Task<decimal> GetBalanceAsync(Guid userId)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var account = await context.Accounts.FirstOrDefaultAsync(a => a.UserId == userId);
        return account?.Balance ?? 0m;
    }

    // Списание средств
    public async Task DebitAsync(Guid userId, decimal amount)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var account = await context.Accounts.FirstOrDefaultAsync(a => a.UserId == userId);
        
        if (account == null)
            throw new InvalidOperationException("Account not found");
            
        if (account.Balance < amount)
            throw new InvalidOperationException("Insufficient funds");
            
        account.Balance -= amount;
        await context.SaveChangesAsync();
    }

    // Пополнение счёта
    public async Task TopUpAsync(Guid userId, decimal amount)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var account = await context.Accounts.FirstOrDefaultAsync(a => a.UserId == userId);
        
        if (account == null)
        {
            context.Accounts.Add(new Account { UserId = userId, Balance = amount });
        }
        else
        {
            account.Balance += amount;
        }
        
        await context.SaveChangesAsync();
    }
}