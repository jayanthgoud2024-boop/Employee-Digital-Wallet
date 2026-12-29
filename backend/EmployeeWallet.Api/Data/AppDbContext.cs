using EmployeeWallet.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeWallet.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users", t =>
            {
                t.HasCheckConstraint("CK_Users_Role", "[Role] IN ('Admin', 'Employee')");
            });

            entity.HasKey(u => u.Id);
            entity.Property(u => u.Username).IsRequired().HasMaxLength(50);
            entity.Property(u => u.FullName).IsRequired().HasMaxLength(100);
            entity.Property(u => u.PasswordHash).IsRequired().HasMaxLength(200);
            entity.Property(u => u.PasswordSalt).IsRequired().HasMaxLength(100);
            entity.Property(u => u.Role).IsRequired().HasMaxLength(20).HasConversion<string>();

            entity.HasIndex(u => u.Username).IsUnique().HasDatabaseName("UX_Users_Username");

            entity.HasOne(u => u.Wallet)
                .WithOne(w => w.User)
                .HasForeignKey<Wallet>(w => w.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Wallet>(entity =>
        {
            entity.ToTable("Wallets", t =>
            {
                t.HasCheckConstraint("CK_Wallets_Balance_NonNegative", "[Balance] >= 0");
                t.HasCheckConstraint("CK_Wallets_Status", "[Status] IN ('Active', 'Frozen')");
            });

            entity.HasKey(w => w.Id);
            entity.Property(w => w.Balance).IsRequired().HasColumnType("decimal(18,2)");
            entity.Property(w => w.Status).IsRequired().HasMaxLength(10).HasConversion<string>().HasDefaultValue(WalletStatus.Active).HasSentinel((WalletStatus)(-1));
            entity.HasIndex(w => w.UserId).IsUnique().HasDatabaseName("UX_Wallets_UserId");
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.ToTable("Transactions", t =>
            {
                t.HasCheckConstraint("CK_Transactions_Amount_Positive", "[Amount] > 0");
                t.HasCheckConstraint("CK_Transactions_Type", "[Type] IN ('Transfer', 'TopUp')");
                t.HasCheckConstraint("CK_Transactions_NoSelfTransfer", "[Type] <> 'Transfer' OR [SenderId] <> [ReceiverId]");
            });

            entity.HasKey(t => t.Id);
            entity.Property(t => t.Amount).IsRequired().HasColumnType("decimal(18,2)");
            entity.Property(t => t.Type).IsRequired().HasMaxLength(20).HasConversion<string>();
            entity.Property(t => t.RequestId).IsRequired().HasMaxLength(100);
            entity.Property(t => t.CreatedAtUtc).IsRequired().HasColumnType("datetime2");

            entity.HasIndex(t => new { t.SenderId, t.RequestId })
                .IsUnique()
                .HasDatabaseName("UX_Transactions_SenderId_RequestId");
            entity.HasIndex(t => new { t.SenderId, t.CreatedAtUtc })
                .HasDatabaseName("IX_Transactions_SenderId_CreatedAtUtc");
            entity.HasIndex(t => new { t.ReceiverId, t.CreatedAtUtc })
                .HasDatabaseName("IX_Transactions_ReceiverId_CreatedAtUtc");

            entity.HasOne(t => t.Sender)
                .WithMany()
                .HasForeignKey(t => t.SenderId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(t => t.Receiver)
                .WithMany()
                .HasForeignKey(t => t.ReceiverId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        SeedData(modelBuilder);
    }

    private static void SeedData(ModelBuilder modelBuilder)
    {
        const string adminSalt = "uPAUmrPPlD6HpsuZ91M2Wg==";
        const string aliceSalt = "6zrGzd0dEFYBEzqwPWDwNg==";
        const string bobSalt = "rXJ+HjCWI6pEiDpznxSThg==";
        const string charlieSalt = "u+GntFxDuSmeXwZpKJqZFg==";
        const string dianaSalt = "u5UWLIIgf45MAlOqo/NgjA==";
        const string ethanSalt = "bVGL1Es1beq9+eIc8r37rg==";

        modelBuilder.Entity<User>().HasData(
            new User { Id = 1, Username = "admin", FullName = "System Administrator", Role = UserRole.Admin, PasswordSalt = adminSalt, PasswordHash = PasswordHasher.HashPassword("Admin@123", adminSalt) },
            new User { Id = 2, Username = "alice", FullName = "Alice Johnson", Role = UserRole.Employee, PasswordSalt = aliceSalt, PasswordHash = PasswordHasher.HashPassword("Employee@123", aliceSalt) },
            new User { Id = 3, Username = "bob", FullName = "Bob Smith", Role = UserRole.Employee, PasswordSalt = bobSalt, PasswordHash = PasswordHasher.HashPassword("Employee@123", bobSalt) },
            new User { Id = 4, Username = "charlie", FullName = "Charlie Brown", Role = UserRole.Employee, PasswordSalt = charlieSalt, PasswordHash = PasswordHasher.HashPassword("Employee@123", charlieSalt) },
            new User { Id = 5, Username = "diana", FullName = "Diana Prince", Role = UserRole.Employee, PasswordSalt = dianaSalt, PasswordHash = PasswordHasher.HashPassword("Employee@123", dianaSalt) },
            new User { Id = 6, Username = "ethan", FullName = "Ethan Hunt", Role = UserRole.Employee, PasswordSalt = ethanSalt, PasswordHash = PasswordHasher.HashPassword("Employee@123", ethanSalt) }
        );

        modelBuilder.Entity<Wallet>().HasData(
            new Wallet { Id = 1, UserId = 1, Balance = 0m, Status = WalletStatus.Active },
            new Wallet { Id = 2, UserId = 2, Balance = 10000.00m, Status = WalletStatus.Active },
            new Wallet { Id = 3, UserId = 3, Balance = 10000.00m, Status = WalletStatus.Active },
            new Wallet { Id = 4, UserId = 4, Balance = 10000.00m, Status = WalletStatus.Active },
            new Wallet { Id = 5, UserId = 5, Balance = 10000.00m, Status = WalletStatus.Active },
            new Wallet { Id = 6, UserId = 6, Balance = 10000.00m, Status = WalletStatus.Active }
        );
    }
}
