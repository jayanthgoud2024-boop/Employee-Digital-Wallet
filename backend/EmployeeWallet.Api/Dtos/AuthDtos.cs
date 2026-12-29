using System.ComponentModel.DataAnnotations;

namespace EmployeeWallet.Api.Dtos;

public class LoginRequest
{
    [Required, StringLength(50, MinimumLength = 1)]
    public string Username { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 1)]
    public string Password { get; set; } = string.Empty;
}

public record LoginResponse(
    string Token,
    DateTime ExpiresAtUtc,
    int UserId,
    string Username,
    string FullName,
    string Role
);
