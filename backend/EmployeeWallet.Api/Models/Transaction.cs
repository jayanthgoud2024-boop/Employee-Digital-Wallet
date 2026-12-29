namespace EmployeeWallet.Api.Models;

public class Transaction
{
    public long Id { get; set; }
    public int SenderId { get; set; }
    public int ReceiverId { get; set; }
    public decimal Amount { get; set; }
    public TransactionType Type { get; set; }
    public string RequestId { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }

    public User Sender { get; set; } = null!;
    public User Receiver { get; set; } = null!;
}
