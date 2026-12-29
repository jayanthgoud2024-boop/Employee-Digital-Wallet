using System.ComponentModel.DataAnnotations;

namespace EmployeeWallet.Api.Dtos;

public class TransferRequest
{
    [Required, StringLength(50, MinimumLength = 1)]
    public string ReceiverUsername { get; set; } = string.Empty;

    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal Amount { get; set; }

    [Required, StringLength(100, MinimumLength = 1)]
    public string RequestId { get; set; } = string.Empty;
}

public class TopUpRequest
{
    [Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal Amount { get; set; }

    [StringLength(100)]
    public string? RequestId { get; set; }
}

public record WalletBalanceResponse(
    int WalletId,
    int UserId,
    string Username,
    string FullName,
    decimal Balance,
    string Status
);

public record TransactionResultResponse(
    long TransactionId,
    string RequestId,
    string Type,
    decimal Amount,
    int SenderId,
    string SenderUsername,
    int ReceiverId,
    string ReceiverUsername,
    DateTime CreatedAtUtc,
    decimal SenderBalance,
    decimal ReceiverBalance,
    bool IsDuplicate
);

public record RecipientDto(int UserId, string Username, string FullName);

public record TransactionHistoryItem(
    long Id,
    string RequestId,
    string Type,
    string Direction,
    decimal Amount,
    int SenderId,
    string SenderUsername,
    int ReceiverId,
    string ReceiverUsername,
    DateTime CreatedAtUtc
);

public record PagedResponse<T>(
    List<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages
);
