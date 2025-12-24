using Microsoft.AspNetCore.Mvc;
using PaymentService.Repositories;

namespace PaymentService.Controllers;

[ApiController]
[Route("balance")]
public class BalanceController(AccountRepository accountRepo) : ControllerBase
{
    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> GetBalance(Guid userId)
    {
        await accountRepo.EnsureAccountExistsAsync(userId);
        var balance = await accountRepo.GetBalanceAsync(userId);
        return Ok(new { Balance = balance });
    }
}