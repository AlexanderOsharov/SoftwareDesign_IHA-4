using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using PaymentService.Models;

namespace PaymentService.Data;

public class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InboxMessage>(entity =>
        {
            entity.HasIndex(e => e.MessageId)
                .IsUnique();
        });

        modelBuilder.Entity<Account>().HasKey(a => a.UserId);
        
        modelBuilder.Entity<InboxMessage>().HasKey(i => i.Id);
        modelBuilder.Entity<InboxMessage>().Property(i => i.ProcessedAt).IsRequired(false);
        
        modelBuilder.Entity<OutboxMessage>()
            .ToTable("PaymentOutboxMessages")
            .HasIndex(o => o.DispatchedAt);
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.ConfigureWarnings(w =>
            w.Ignore(RelationalEventId.PendingModelChangesWarning));
    }
}