using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PaymentService.Data;

namespace PaymentService;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<PaymentDbContext>
{
    public PaymentDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<PaymentDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("DB_CONNECTION")
            ?? "Host=localhost;Database=onlinestore;Username=storeuser;Password=securepassword123";
        optionsBuilder.UseNpgsql(connectionString);
        return new PaymentDbContext(optionsBuilder.Options);
    }
}