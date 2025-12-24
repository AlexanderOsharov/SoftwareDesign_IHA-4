using System.ComponentModel.DataAnnotations;

namespace PaymentService.Models;

public class OutboxMessage
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string EventType { get; set; }

    public required string Payload { get; set; }

    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    public DateTime? DispatchedAt { get; set; }
}