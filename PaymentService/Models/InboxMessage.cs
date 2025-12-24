using System.ComponentModel.DataAnnotations;

namespace PaymentService.Models;

public class InboxMessage
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();
    
    public string MessageId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTime? ProcessedAt { get; set; }
}