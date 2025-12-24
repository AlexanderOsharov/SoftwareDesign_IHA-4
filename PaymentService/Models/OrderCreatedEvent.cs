namespace PaymentService.Models;

public record OrderCreatedEvent
{
    public Guid OrderId { get; init; }
    public Guid UserId { get; init; }
    public decimal Amount { get; init; }
    public DateTime CreatedAt { get; init; }
}