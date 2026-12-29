using EmployeeWallet.Api.Data;
using EmployeeWallet.Api.Dtos;
using EmployeeWallet.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EmployeeWallet.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly TokenService _tokenService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(AppDbContext context, TokenService tokenService, ILogger<AuthController> logger)
    {
        _context = context;
        _tokenService = tokenService;
        _logger = logger;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var user = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == request.Username);

        if (user is null || !PasswordHasher.VerifyPassword(request.Password, user.PasswordSalt, user.PasswordHash))
        {
            _logger.LogWarning("Failed login attempt for username {Username}", request.Username);
            return Unauthorized(new { error = "Invalid username or password." });
        }

        var tokenResult = _tokenService.CreateToken(user);
        _logger.LogInformation("User {Username} ({Role}) logged in", user.Username, user.Role);

        return Ok(new LoginResponse(
            tokenResult.Token,
            tokenResult.ExpiresAtUtc,
            user.Id,
            user.Username,
            user.FullName,
            user.Role.ToString()));
    }
}
