using Microsoft.AspNetCore.Mvc;
using PaymentService.Repositories;
using PaymentService.Models;
using System.Text.Json;

namespace PaymentService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AccountController : ControllerBase
{
    private readonly AccountRepository _accountRepo;
    private readonly ILogger<AccountController> _logger;

    public AccountController(AccountRepository accountRepo, ILogger<AccountController> logger)
    {
        _accountRepo = accountRepo;
        _logger = logger;
    }

    [HttpPost("topup")]
    public async Task<IActionResult> TopUpBalance([FromBody] TopUpRequest request)
    {
        if (request == null || request.UserId == Guid.Empty || request.Amount <= 0)
        {
            _logger.LogWarning("Invalid topup request: {@Request}", request);
            return BadRequest(new { Error = "Invalid request data. UserId must be a valid GUID and Amount must be positive." });
        }

        try
        {
            await _accountRepo.EnsureAccountExistsAsync(request.UserId);
            await _accountRepo.TopUpAsync(request.UserId, request.Amount);
            var balance = await _accountRepo.GetBalanceAsync(request.UserId);

            _logger.LogInformation("✅ Balance topped up for user {UserId}. New balance: {Balance}", 
                request.UserId, balance);

            // 🔥 Асинхронно запускаем проверку ожидающих заказов
            _ = Task.Run(async () => 
            {
                try
                {
                    await ProcessPendingOrdersDirectAsync(request.UserId, balance);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ Error in background order processing");
                }
            });

            return Ok(new 
            { 
                Success = true,
                UserId = request.UserId,
                Amount = request.Amount,
                Balance = balance,
                Timestamp = DateTime.UtcNow,
                Message = $"Balance successfully topped up to {balance:F2}"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing topup for user {UserId}", request.UserId);
            return StatusCode(500, new { Error = "Internal server error", Details = ex.Message });
        }
    }

    [HttpGet("balance/{userId:guid}")]
    public async Task<IActionResult> GetBalance(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            return BadRequest(new { Error = "Invalid User ID" });
        }

        try
        {
            await _accountRepo.EnsureAccountExistsAsync(userId);
            var balance = await _accountRepo.GetBalanceAsync(userId);
            
            return Ok(new 
            { 
                UserId = userId,
                Balance = balance,
                Timestamp = DateTime.UtcNow,
                Message = $"Current balance: {balance:F2}"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting balance for user {UserId}", userId);
            return StatusCode(500, new { Error = "Internal server error", Details = ex.Message });
        }
    }

    [HttpPost("debit")]
    public async Task<IActionResult> DebitAccount([FromBody] DebitRequest request)
    {
        if (request == null || request.UserId == Guid.Empty || request.Amount <= 0)
        {
            return BadRequest(new { Error = "Invalid request data" });
        }

        try
        {
            await _accountRepo.EnsureAccountExistsAsync(request.UserId);
            await _accountRepo.DebitAsync(request.UserId, request.Amount);
            var balance = await _accountRepo.GetBalanceAsync(request.UserId);

            _logger.LogInformation("✅ Debit successful: User={UserId}, Amount={Amount}, NewBalance={Balance}",
                request.UserId, request.Amount, balance);

            return Ok(new 
            { 
                Success = true,
                UserId = request.UserId,
                Amount = request.Amount,
                Balance = balance,
                Timestamp = DateTime.UtcNow,
                Message = $"Payment of {request.Amount:F2} completed successfully. New balance: {balance:F2}"
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Account not found"))
        {
            return NotFound(new { Error = "Account not found" });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Insufficient funds"))
        {
            var balance = await _accountRepo.GetBalanceAsync(request.UserId);
            return BadRequest(new { 
                Error = "Insufficient funds", 
                CurrentBalance = balance,
                RequiredAmount = request.Amount,
                Shortage = request.Amount - balance
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing debit for user {UserId}", request.UserId);
            return StatusCode(500, new { Error = "Internal server error" });
        }
    }

    /// <summary>
    /// Прямая обработка ожидающих заказов (без IHttpClientFactory)
    /// </summary>
    private async Task ProcessPendingOrdersDirectAsync(Guid userId, decimal currentBalance)
    {
        try
        {
            _logger.LogInformation("🔄 [AUTO-PAYMENT] Checking pending orders for user {UserId} (balance: {Balance})", 
                userId, currentBalance);

            using var httpClient = new HttpClient();
            httpClient.BaseAddress = new Uri("http://order-service:80");
            httpClient.Timeout = TimeSpan.FromSeconds(30);

            // 🔥 ПЕРВОЕ: Получаем заказы пользователя
            var response = await httpClient.GetAsync($"/orders?userId={userId}");
        
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("❌ [AUTO-PAYMENT] Failed to get orders for user {UserId}: {StatusCode}", 
                    userId, response.StatusCode);
                return;
            }

            var responseContent = await response.Content.ReadAsStringAsync();
            _logger.LogDebug("📦 [AUTO-PAYMENT] Orders response: {Response}", responseContent);
        
            // Используем JsonDocument для гибкого парсинга
            using var doc = JsonDocument.Parse(responseContent);
            var orders = doc.RootElement.EnumerateArray().ToList();

            if (!orders.Any())
            {
                _logger.LogInformation("ℹ️ [AUTO-PAYMENT] No orders found for user {UserId}", userId);
                return;
            }

            _logger.LogInformation("📋 [AUTO-PAYMENT] Found {Count} orders for user {UserId}", 
                orders.Count, userId);

            bool foundPayableOrders = false;
        
            // Фильтруем заказы, которые можно оплатить
            foreach (var order in orders)
            {
                try
                {
                    var orderId = Guid.Parse(order.GetProperty("id").GetString()!);
                    var amount = order.GetProperty("amount").GetDecimal();
                    var status = order.GetProperty("status").GetString()!;

                    _logger.LogDebug("📝 [AUTO-PAYMENT] Checking order {OrderId}: amount={Amount}, status={Status}", 
                        orderId, amount, status);

                    // 🔥 ВТОРОЕ: Проверяем условия для автоматической оплаты
                    if ((status == "PaymentFailed" || status == "WaitingForFunds") && 
                        amount <= currentBalance)
                    {
                        foundPayableOrders = true;
                        _logger.LogInformation("🎯 [AUTO-PAYMENT] Found payable order {OrderId}, amount: {Amount}, status: {Status}", 
                            orderId, amount, status);

                        // 🔥 ТРЕТЬЕ: Пытаемся оплатить через payment-service
                        try
                        {
                            // Создаем отдельный HttpClient для payment-service
                            using var paymentClient = new HttpClient();
                            paymentClient.BaseAddress = new Uri("http://payment-service:80");
                            paymentClient.Timeout = TimeSpan.FromSeconds(30);
                        
                            _logger.LogInformation("💳 [AUTO-PAYMENT] Attempting payment for order {OrderId}", orderId);
                        
                            var debitResponse = await paymentClient.PostAsJsonAsync(
                                "api/account/debit", 
                                new { 
                                    UserId = userId, 
                                    Amount = amount,
                                    OrderId = orderId // Добавляем OrderId для отслеживания
                                });
                        
                            if (debitResponse.IsSuccessStatusCode)
                            {
                                var result = await debitResponse.Content.ReadAsStringAsync();
                                _logger.LogInformation("✅ [AUTO-PAYMENT] SUCCESS for order {OrderId}: {Result}", 
                                    orderId, result);
                            
                                currentBalance -= amount; // Обновляем локальный баланс
                            
                                // 🔥 ЧЕТВЕРТОЕ: Обновляем статус заказа через order-service
                                try
                                {
                                    var updateResponse = await httpClient.PutAsJsonAsync(
                                        $"/orders/{orderId}/status",
                                        new { Status = "Finished" });
                                
                                    if (updateResponse.IsSuccessStatusCode)
                                    {
                                        _logger.LogInformation("🔄 [AUTO-PAYMENT] Order {OrderId} status updated to Finished", orderId);
                                    }
                                    else
                                    {
                                        _logger.LogWarning("⚠️ [AUTO-PAYMENT] Failed to update order status: {StatusCode}", 
                                            updateResponse.StatusCode);
                                    }
                                }
                                catch (Exception updateEx)
                                {
                                    _logger.LogError(updateEx, "❌ [AUTO-PAYMENT] Error updating order status");
                                }
                            }
                            else
                            {
                                var errorContent = await debitResponse.Content.ReadAsStringAsync();
                                _logger.LogWarning("⚠️ [AUTO-PAYMENT] FAILED for order {OrderId}: {Error}", 
                                    orderId, errorContent);
                            }
                        }
                        catch (Exception paymentEx)
                        {
                            _logger.LogError(paymentEx, "❌ [AUTO-PAYMENT] Payment exception for order {OrderId}", orderId);
                        }
                    }
                    else
                    {
                        _logger.LogDebug("⏭️ [AUTO-PAYMENT] Skipping order {OrderId}: status={Status}, amount={Amount}, balance={Balance}", 
                            orderId, status, amount, currentBalance);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "❌ [AUTO-PAYMENT] Error processing order");
                }
            }

            if (!foundPayableOrders)
            {
                _logger.LogInformation("ℹ️ [AUTO-PAYMENT] No payable orders found for user {UserId}", userId);
            }
            else
            {
                _logger.LogInformation("✅ [AUTO-PAYMENT] Finished processing orders for user {UserId}", userId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ [AUTO-PAYMENT] Critical error processing pending orders for user {UserId}", userId);
        }
    }
}

public record TopUpRequest(Guid UserId, decimal Amount);
public record DebitRequest(Guid UserId, decimal Amount);