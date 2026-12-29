using EmployeeWallet.Api.Data;
using EmployeeWallet.Api.Dtos;
using EmployeeWallet.Api.Errors;
using EmployeeWallet.Api.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EmployeeWallet.Api.Services;

public class WalletService
{
    private const decimal DailyTransferLimit = 10_000m;
    private const decimal MaxDecimal182 = 9_999_999_999_999_999.99m;

    // India Standard Time is always UTC+05:30 (no daylight saving).
    private static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);

    private readonly AppDbContext _context;
    private readonly ILogger<WalletService> _logger;

    public WalletService(AppDbContext context, ILogger<WalletService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<WalletBalanceResponse> GetBalanceByUserIdAsync(int userId, CancellationToken ct)
    {
        var wallet = await _context.Wallets
            .AsNoTracking()
            .Include(w => w.User)
            .FirstOrDefaultAsync(w => w.UserId == userId, ct);

        if (wallet is null)
        {
            throw new AppException("Wallet not found for current user.", StatusCodes.Status404NotFound, "WALLET_NOT_FOUND");
        }

        return ToBalanceResponse(wallet);
    }

    public async Task<List<WalletBalanceResponse>> GetAllWalletsAsync(CancellationToken ct)
    {
        return await _context.Wallets
            .AsNoTracking()
            .Include(w => w.User)
            .OrderBy(w => w.Id)
            .Select(w => new WalletBalanceResponse(
                w.Id, w.UserId, w.User.Username, w.User.FullName, w.Balance, w.Status.ToString()))
            .ToListAsync(ct);
    }

    public async Task<List<RecipientDto>> GetRecipientsAsync(int currentUserId, CancellationToken ct)
    {
        return await _context.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Employee && u.Id != currentUserId)
            .OrderBy(u => u.Username)
            .Select(u => new RecipientDto(u.Id, u.Username, u.FullName))
            .ToListAsync(ct);
    }

    public async Task<TransactionResultResponse> TransferAsync(int senderUserId, TransferRequest request, CancellationToken ct)
    {
        ValidateAmount(request.Amount);

        if (string.IsNullOrWhiteSpace(request.RequestId))
        {
            throw new AppException("RequestId is required.", StatusCodes.Status400BadRequest, "VALIDATION_ERROR");
        }

        var requestId = request.RequestId.Trim();
        var receiverUsername = request.ReceiverUsername.Trim();

        var senderWalletId = await _context.Wallets
            .AsNoTracking()
            .Where(w => w.UserId == senderUserId)
            .Select(w => (int?)w.Id)
            .SingleOrDefaultAsync(ct)
            ?? throw new AppException("Sender wallet not found.", StatusCodes.Status404NotFound, "WALLET_NOT_FOUND");

        var senderUsername = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == senderUserId)
            .Select(u => u.Username)
            .SingleAsync(ct);

        var receiver = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == receiverUsername, ct)
            ?? throw new AppException($"User '{receiverUsername}' not found.", StatusCodes.Status404NotFound, "RECEIVER_NOT_FOUND");

        if (receiver.Id == senderUserId)
        {
            throw new AppException("You cannot transfer money to yourself.", StatusCodes.Status400BadRequest, "SELF_TRANSFER");
        }

        if (receiver.Role != UserRole.Employee)
        {
            throw new AppException("Transfers are allowed only to employee wallets.", StatusCodes.Status400BadRequest, "INVALID_RECIPIENT");
        }

        var receiverWalletId = await _context.Wallets
            .AsNoTracking()
            .Where(w => w.UserId == receiver.Id)
            .Select(w => (int?)w.Id)
            .SingleOrDefaultAsync(ct)
            ?? throw new AppException("Recipient wallet not found.", StatusCodes.Status404NotFound, "WALLET_NOT_FOUND");

        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            _context.ChangeTracker.Clear();

            // Lock one wallet row at a time, lowest wallet Id first, to prevent deadlocks.
            Wallet? senderWallet = null;
            Wallet? receiverWallet = null;
            foreach (var walletId in new[] { senderWalletId, receiverWalletId }.Distinct().OrderBy(id => id))
            {
                var locked = await LockWalletAsync(walletId, ct);
                if (locked.Id == senderWalletId) senderWallet = locked;
                if (locked.Id == receiverWalletId) receiverWallet = locked;
            }

            // 1. Check request ID (idempotency)
            var existing = await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.SenderId == senderUserId && t.RequestId == requestId, ct);

            if (existing is not null)
            {
                var duplicateResult = await BuildDuplicateResultAsync(existing, request.Amount, receiver.Id, TransactionType.Transfer, ct);
                await tx.CommitAsync(ct);
                return duplicateResult;
            }

            // 2. Check wallet status
            if (senderWallet!.Status != WalletStatus.Active)
            {
                throw new AppException("Your wallet is frozen and cannot send money.", StatusCodes.Status400BadRequest, "SENDER_WALLET_FROZEN");
            }
            if (receiverWallet!.Status != WalletStatus.Active)
            {
                throw new AppException("Recipient wallet is frozen and cannot receive money.", StatusCodes.Status400BadRequest, "RECEIVER_WALLET_FROZEN");
            }

            // 3. Check balance
            if (senderWallet.Balance < request.Amount)
            {
                throw new AppException($"Insufficient balance. Available balance: {senderWallet.Balance:F2}.", StatusCodes.Status400BadRequest, "INSUFFICIENT_BALANCE");
            }

            // 4. Check daily transfer limit (IST calendar day, 10,000)
            var nowUtc = DateTime.UtcNow;
            var (dayStartUtc, dayEndUtc) = GetIstDayUtcRange(nowUtc);

            var todaySent = await _context.Transactions
                .Where(t => t.SenderId == senderUserId
                    && t.Type == TransactionType.Transfer
                    && t.CreatedAtUtc >= dayStartUtc
                    && t.CreatedAtUtc < dayEndUtc)
                .SumAsync(t => (decimal?)t.Amount, ct) ?? 0m;

            if (todaySent + request.Amount > DailyTransferLimit)
            {
                throw new AppException(
                    $"Daily transfer limit of {DailyTransferLimit:F2} exceeded. Already transferred today (IST): {todaySent:F2}.",
                    StatusCodes.Status400BadRequest,
                    "DAILY_LIMIT_EXCEEDED");
            }

            senderWallet.Balance -= request.Amount;
            receiverWallet.Balance += request.Amount;

            var transaction = new Transaction
            {
                SenderId = senderUserId,
                ReceiverId = receiver.Id,
                Amount = request.Amount,
                Type = TransactionType.Transfer,
                RequestId = requestId,
                CreatedAtUtc = nowUtc
            };
            _context.Transactions.Add(transaction);

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            _logger.LogInformation(
                "Transfer {TransactionId} succeeded: {Sender} -> {Receiver}, Amount={Amount}, RequestId={RequestId}",
                transaction.Id, senderUserId, receiver.Id, request.Amount, requestId);

            return new TransactionResultResponse(
                transaction.Id,
                transaction.RequestId,
                transaction.Type.ToString(),
                transaction.Amount,
                senderUserId,
                senderUsername,
                receiver.Id,
                receiver.Username,
                transaction.CreatedAtUtc,
                senderWallet.Balance,
                receiverWallet.Balance,
                false);
        }
        catch (AppException)
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException ex) when (IsUniqueKeyViolation(ex))
        {
            // Safety net in case two requests raced past the unique index check.
            await tx.RollbackAsync(ct);
            _logger.LogWarning("Unique index on (SenderId, RequestId) hit for RequestId {RequestId}; fetching original.", requestId);

            var existing = await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.SenderId == senderUserId && t.RequestId == requestId, ct);

            if (existing is null)
            {
                throw;
            }

            _context.ChangeTracker.Clear();
            return await BuildDuplicateResultAsync(existing, request.Amount, receiver.Id, TransactionType.Transfer, ct);
        }
    }

    public async Task<TransactionResultResponse> TopUpAsync(int walletId, int adminUserId, TopUpRequest request, CancellationToken ct)
    {
        ValidateAmount(request.Amount);

        var requestId = string.IsNullOrWhiteSpace(request.RequestId)
            ? Guid.NewGuid().ToString("N")
            : request.RequestId.Trim();

        var targetUserId = await _context.Wallets
            .AsNoTracking()
            .Where(w => w.Id == walletId)
            .Select(w => (int?)w.UserId)
            .SingleOrDefaultAsync(ct)
            ?? throw new AppException($"Wallet {walletId} not found.", StatusCodes.Status404NotFound, "WALLET_NOT_FOUND");

        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            _context.ChangeTracker.Clear();

            var wallet = await LockWalletAsync(walletId, ct);

            // 1. Check request ID
            var existing = await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.SenderId == adminUserId && t.RequestId == requestId, ct);

            if (existing is not null)
            {
                var duplicateResult = await BuildDuplicateResultAsync(existing, request.Amount, wallet.UserId, TransactionType.TopUp, ct);
                await tx.CommitAsync(ct);
                return duplicateResult;
            }

            // 2. Check wallet status (frozen wallet cannot receive money)
            if (wallet.Status != WalletStatus.Active)
            {
                throw new AppException("Wallet is frozen and cannot receive money.", StatusCodes.Status400BadRequest, "WALLET_FROZEN");
            }

            if (wallet.Balance + request.Amount > MaxDecimal182)
            {
                throw new AppException("Top-up would exceed the maximum wallet balance.", StatusCodes.Status400BadRequest, "BALANCE_OVERFLOW");
            }

            var nowUtc = DateTime.UtcNow;
            wallet.Balance += request.Amount;

            var transaction = new Transaction
            {
                SenderId = adminUserId,
                ReceiverId = wallet.UserId,
                Amount = request.Amount,
                Type = TransactionType.TopUp,
                RequestId = requestId,
                CreatedAtUtc = nowUtc
            };
            _context.Transactions.Add(transaction);

            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            _logger.LogInformation(
                "TopUp {TransactionId} succeeded: Wallet {WalletId}, Amount={Amount}, RequestId={RequestId}, ByAdmin={AdminId}",
                transaction.Id, walletId, request.Amount, requestId, adminUserId);

            return await BuildResultFromIdsAsync(transaction, false, ct);
        }
        catch (AppException)
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException ex) when (IsUniqueKeyViolation(ex))
        {
            await tx.RollbackAsync(ct);
            var existing = await _context.Transactions
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.SenderId == adminUserId && t.RequestId == requestId, ct);

            if (existing is null)
            {
                throw;
            }

            _context.ChangeTracker.Clear();
            return await BuildDuplicateResultAsync(existing, request.Amount, targetUserId, TransactionType.TopUp, ct);
        }
    }

    public async Task<WalletBalanceResponse> SetWalletStatusAsync(int walletId, WalletStatus status, CancellationToken ct)
    {
        await using var tx = await _context.Database.BeginTransactionAsync(ct);
        _context.ChangeTracker.Clear();

        var wallet = await LockWalletAsync(walletId, ct);
        wallet.Status = status;

        await _context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        _logger.LogInformation("Wallet {WalletId} status set to {Status}", walletId, status);

        return await GetBalanceByUserIdAsync(wallet.UserId, ct);
    }

    public async Task<PagedResponse<TransactionHistoryItem>> GetHistoryAsync(
        int userId,
        DateOnly? fromDate,
        DateOnly? toDate,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (page < 1)
        {
            throw new AppException("page must be 1 or greater.", StatusCodes.Status400BadRequest, "VALIDATION_ERROR");
        }
        if (pageSize < 1 || pageSize > 100)
        {
            throw new AppException("pageSize must be between 1 and 100.", StatusCodes.Status400BadRequest, "VALIDATION_ERROR");
        }
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            throw new AppException("fromDate cannot be after toDate.", StatusCodes.Status400BadRequest, "VALIDATION_ERROR");
        }

        var query = _context.Transactions
            .AsNoTracking()
            .Where(t => t.SenderId == userId || t.ReceiverId == userId);

        if (fromDate.HasValue)
        {
            var fromUtc = fromDate.Value.ToDateTime(TimeOnly.MinValue) - IstOffset;
            query = query.Where(t => t.CreatedAtUtc >= fromUtc);
        }

        if (toDate.HasValue)
        {
            // Include the entire end day in IST.
            var toExclusiveUtc = toDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue) - IstOffset;
            query = query.Where(t => t.CreatedAtUtc < toExclusiveUtc);
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TransactionHistoryItem(
                t.Id,
                t.RequestId,
                t.Type.ToString(),
                t.SenderId == userId ? "Sent" : "Received",
                t.Amount,
                t.SenderId,
                t.Sender.Username,
                t.ReceiverId,
                t.Receiver.Username,
                t.CreatedAtUtc))
            .ToListAsync(ct);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResponse<TransactionHistoryItem>(items, page, pageSize, totalCount, totalPages);
    }

    private async Task<Wallet> LockWalletAsync(int walletId, CancellationToken ct)
    {
        var rows = await _context.Wallets
            .FromSqlRaw("SELECT * FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE Id = {0}", walletId)
            .ToListAsync(ct);

        return rows.SingleOrDefault()
            ?? throw new AppException($"Wallet {walletId} not found.", StatusCodes.Status404NotFound, "WALLET_NOT_FOUND");
    }

    private async Task<TransactionResultResponse> BuildDuplicateResultAsync(
        Transaction existing,
        decimal requestedAmount,
        int requestedCounterpartyUserId,
        TransactionType expectedType,
        CancellationToken ct)
    {
        var isSamePayload = existing.Type == expectedType
            && existing.Amount == requestedAmount
            && existing.ReceiverId == requestedCounterpartyUserId;

        if (!isSamePayload)
        {
            throw new AppException(
                "RequestId has already been used with different transaction details.",
                StatusCodes.Status409Conflict,
                "IDEMPOTENCY_CONFLICT");
        }

        _logger.LogInformation("Idempotent replay for RequestId {RequestId}, returning Transaction {TransactionId}.", existing.RequestId, existing.Id);
        return await BuildResultFromIdsAsync(existing, true, ct);
    }

    private async Task<TransactionResultResponse> BuildResultFromIdsAsync(Transaction t, bool isDuplicate, CancellationToken ct)
    {
        var users = await _context.Users
            .AsNoTracking()
            .Where(u => u.Id == t.SenderId || u.Id == t.ReceiverId)
            .Select(u => new { u.Id, u.Username })
            .ToListAsync(ct);

        var balances = await _context.Wallets
            .AsNoTracking()
            .Where(w => w.UserId == t.SenderId || w.UserId == t.ReceiverId)
            .ToDictionaryAsync(w => w.UserId, w => w.Balance, ct);

        return new TransactionResultResponse(
            t.Id,
            t.RequestId,
            t.Type.ToString(),
            t.Amount,
            t.SenderId,
            users.First(u => u.Id == t.SenderId).Username,
            t.ReceiverId,
            users.First(u => u.Id == t.ReceiverId).Username,
            t.CreatedAtUtc,
            balances[t.SenderId],
            balances[t.ReceiverId],
            isDuplicate);
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount <= 0m)
        {
            throw new AppException("Amount must be greater than zero.", StatusCodes.Status400BadRequest, "INVALID_AMOUNT");
        }
        if (amount != decimal.Round(amount, 2))
        {
            throw new AppException("Amount cannot have more than 2 decimal places.", StatusCodes.Status400BadRequest, "INVALID_AMOUNT_PRECISION");
        }
        if (amount > MaxDecimal182)
        {
            throw new AppException("Amount is too large.", StatusCodes.Status400BadRequest, "INVALID_AMOUNT");
        }
    }

    private static (DateTime startUtc, DateTime endUtc) GetIstDayUtcRange(DateTime nowUtc)
    {
        var nowIst = nowUtc + IstOffset;
        var startUtc = new DateTime(nowIst.Year, nowIst.Month, nowIst.Day, 0, 0, 0, DateTimeKind.Unspecified) - IstOffset;
        return (startUtc, startUtc.AddDays(1));
    }

    private static WalletBalanceResponse ToBalanceResponse(Wallet w) =>
        new(w.Id, w.UserId, w.User.Username, w.User.FullName, w.Balance, w.Status.ToString());

    private static bool IsUniqueKeyViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2627 || sqlEx.Number == 2601);
}
