using Microsoft.AspNetCore.Mvc;
using PaymentService.Repositories;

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

            _logger.LogInformation("Topup successful: User={UserId}, Amount={Amount}, NewBalance={Balance}",
                request.UserId, request.Amount, balance);

            return Ok(new 
            { 
                Success = true,
                UserId = request.UserId,
                Amount = request.Amount,
                Balance = balance,
                Timestamp = DateTime.UtcNow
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
                Timestamp = DateTime.UtcNow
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

            _logger.LogInformation("Debit successful: User={UserId}, Amount={Amount}, NewBalance={Balance}",
                request.UserId, request.Amount, balance);

            return Ok(new 
            { 
                Success = true,
                UserId = request.UserId,
                Amount = request.Amount,
                Balance = balance,
                Timestamp = DateTime.UtcNow
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Account not found"))
        {
            return NotFound(new { Error = "Account not found" });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Insufficient funds"))
        {
            return BadRequest(new { Error = "Insufficient funds" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing debit for user {UserId}", request.UserId);
            return StatusCode(500, new { Error = "Internal server error" });
        }
    }
}

public record TopUpRequest(Guid UserId, decimal Amount);
public record DebitRequest(Guid UserId, decimal Amount);