namespace EmployeeWallet.Api.Models;

public class Wallet
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public decimal Balance { get; set; }
    public WalletStatus Status { get; set; } = WalletStatus.Active;

    public User User { get; set; } = null!;
}
