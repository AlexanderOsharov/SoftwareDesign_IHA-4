namespace OrderService.Models;

public enum OrderStatus
{
    Created,
    PaymentPending,
    PaymentFailed,
    WaitingForFunds,
    Finished,
    Cancelled
}