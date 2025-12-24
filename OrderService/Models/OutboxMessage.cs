using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace OrderService.Models;

public class OutboxMessage
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();
    
    [MaxLength(100)]
    public required string EventType { get; set; }
    
    public required string Payload { get; set; }
    
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    
    public DateTime? DispatchedAt { get; set; }
}