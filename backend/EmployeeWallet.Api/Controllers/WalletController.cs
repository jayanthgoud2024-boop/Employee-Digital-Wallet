using EmployeeWallet.Api.Dtos;
using EmployeeWallet.Api.Extensions;
using EmployeeWallet.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeWallet.Api.Controllers;

[ApiController]
[Route("api/wallet")]
[Authorize]
public class WalletController : ControllerBase
{
    private readonly WalletService _walletService;

    public WalletController(WalletService walletService)
    {
        _walletService = walletService;
    }

    [HttpGet("balance")]
    [ProducesResponseType(typeof(WalletBalanceResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletBalanceResponse>> GetBalance(CancellationToken ct)
    {
        var result = await _walletService.GetBalanceByUserIdAsync(User.GetUserId(), ct);
        return Ok(result);
    }

    [HttpPost("transfer")]
    [Authorize(Roles = "Employee")]
    [ProducesResponseType(typeof(TransactionResultResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TransactionResultResponse>> Transfer(TransferRequest request, CancellationToken ct)
    {
        var result = await _walletService.TransferAsync(User.GetUserId(), request, ct);
        return Ok(result);
    }

    [HttpGet("history")]
    [ProducesResponseType(typeof(PagedResponse<TransactionHistoryItem>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResponse<TransactionHistoryItem>>> GetHistory(
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await _walletService.GetHistoryAsync(User.GetUserId(), fromDate, toDate, page, pageSize, ct);
        return Ok(result);
    }

    [HttpGet("recipients")]
    [Authorize(Roles = "Employee")]
    [ProducesResponseType(typeof(List<RecipientDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<RecipientDto>>> GetRecipients(CancellationToken ct)
    {
        var result = await _walletService.GetRecipientsAsync(User.GetUserId(), ct);
        return Ok(result);
    }
}
