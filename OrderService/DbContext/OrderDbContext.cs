using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using OrderService.Models;

namespace OrderService.Repositories;

public class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>().HasKey(o => o.Id);
        modelBuilder.Entity<Order>().Property(o => o.UserId).IsRequired();
        modelBuilder.Entity<Order>().Property(o => o.Amount).HasColumnType("decimal(18,2)").IsRequired();
        modelBuilder.Entity<Order>().Property(o => o.Status).IsRequired();
        modelBuilder.Entity<Order>().Property(o => o.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        modelBuilder.Entity<Order>().Property(o => o.UpdatedAt).IsRequired(false);
        
        modelBuilder.Entity<OutboxMessage>()
            .ToTable("OrderOutboxMessages")
            .HasIndex(m => m.DispatchedAt);
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }
}