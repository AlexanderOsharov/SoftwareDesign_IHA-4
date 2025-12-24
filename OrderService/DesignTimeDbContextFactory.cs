using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using OrderService.Repositories;

namespace OrderService;

public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OrderDbContext>
{
    public OrderDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<OrderDbContext>();
        var connectionString = "Host=localhost;Database=onlinestore;Username=storeuser;Password=securepassword123";
        optionsBuilder.UseNpgsql(connectionString);
        return new OrderDbContext(optionsBuilder.Options);
    }
}