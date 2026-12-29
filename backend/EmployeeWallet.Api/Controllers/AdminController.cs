using EmployeeWallet.Api.Dtos;
using EmployeeWallet.Api.Extensions;
using EmployeeWallet.Api.Models;
using EmployeeWallet.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeWallet.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin")]
public class AdminController : ControllerBase
{
    private readonly WalletService _walletService;

    public AdminController(WalletService walletService)
    {
        _walletService = walletService;
    }

    [HttpGet("wallets")]
    [ProducesResponseType(typeof(List<WalletBalanceResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<WalletBalanceResponse>>> GetWallets(CancellationToken ct)
    {
        var result = await _walletService.GetAllWalletsAsync(ct);
        return Ok(result);
    }

    [HttpPost("wallets/{walletId}/top-up")]
    [ProducesResponseType(typeof(TransactionResultResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TransactionResultResponse>> TopUp(int walletId, TopUpRequest request, CancellationToken ct)
    {
        var result = await _walletService.TopUpAsync(walletId, User.GetUserId(), request, ct);
        return Ok(result);
    }

    [HttpPost("wallets/{walletId}/freeze")]
    [ProducesResponseType(typeof(WalletBalanceResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletBalanceResponse>> Freeze(int walletId, CancellationToken ct)
    {
        var result = await _walletService.SetWalletStatusAsync(walletId, WalletStatus.Frozen, ct);
        return Ok(result);
    }

    [HttpPost("wallets/{walletId}/activate")]
    [ProducesResponseType(typeof(WalletBalanceResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<WalletBalanceResponse>> Activate(int walletId, CancellationToken ct)
    {
        var result = await _walletService.SetWalletStatusAsync(walletId, WalletStatus.Active, ct);
        return Ok(result);
    }
}
