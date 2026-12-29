# Employee Digital Wallet

A full-stack employee wallet application built with **.NET 10 Web API**, **EF Core 10 (Code First)**, **SQL Server**, and **Angular 18**.

Employees hold money in company wallets and can transfer money to other employees. Admins can top up wallets and freeze/activate wallets. Money is protected so it is **never lost, duplicated, or spent twice**, even when multiple API instances process parallel requests at the same time.

---

## 1. Repository Layout

This is a single Git repository containing the backend, tests, and frontend, plus one root solution file (`EmployeeWallet.slnx`):

```text
EmployeeWallet/
├── EmployeeWallet.slnx              # Root .NET solution (includes API + test console projects)
├── README.md                        # Setup, run commands, versions, decisions, assumptions
├── EXPLAIN.md                       # Plain-English explanation of transfer flow and files
├── .gitignore                       # Ignores bin/obj, node_modules, dist, task.pdf, etc.
├── backend/
│   └── EmployeeWallet.Api/          # .NET 10 Web API (controllers, EF Core, migrations, services)
├── tests/
│   └── EmployeeWallet.TransferTests/ # Console app: multi-instance parallel safety tests
└── frontend/                        # Angular 18 application (standalone components)
```

`task.pdf` is intentionally excluded from Git via `.gitignore`.

---

## 2. Exact Versions Used

| Component | Version (exact) | Notes |
|---|---|---|
| **.NET SDK** | **10.0.401** | `dotnet --version` |
| **.NET Runtime** | **10.0.12** (`Microsoft.NETCore.App` and `Microsoft.AspNetCore.App` 10.0.12) | Target framework `net10.0` |
| **Entity Framework Core** | **10.0.16** (`Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Design` all `10.0.16`) | EF Core Code First |
| **dotnet-ef CLI tool** | **10.0.16** | `dotnet ef --version` |
| **ASP.NET Core JWT Bearer** | **10.0.16** (`Microsoft.AspNetCore.Authentication.JwtBearer`) | JWT auth |
| **Swashbuckle (Swagger)** | **10.0.1** (`Swashbuckle.AspNetCore`, `Microsoft.OpenApi` 2.12.0 resolved) | Swagger UI with JWT Authorize button |
| **SQL Server driver** | **6.1.8** (`Microsoft.Data.SqlClient`) | Used by API (transitive) and tests (direct) |
| **SQL Server** | **Microsoft SQL Server 2025 Express Edition (64-bit), RTM-GDR KB5136058, version 17.0.1165.4** | Instance `.\SQLEXPRESS`, Windows Authentication (`Trusted_Connection=True`), `TrustServerCertificate=True` |
| **Angular (framework)** | **18.2.14** (`@angular/core` and `@angular/*` packages resolved to 18.2.14) | Standalone components |
| **Angular CLI** | **18.2.21** (`@angular/cli` and `@angular-devkit/build-angular` 18.2.21) | Build/serve |
| **TypeScript** | **5.5.4** | |
| **RxJS** | **7.8.2** | |
| **Node.js** | **v22.24.0** | `node -v` |
| **npm** | **10.9.9** | `npm -v` |
| **dotnet tool / global ng** | Global `ng` 18.2.21 (local CLI 18.2.21 used via `npm start` / `npx ng`) | |

---

## 3. Prerequisites

Install these on your local Windows machine:

1. **.NET 10 SDK** (10.0.401 or later 10.0.x band).
2. **SQL Server Express** with instance name `.\SQLEXPRESS` (or update `ConnectionStrings:DefaultConnection` in `backend/EmployeeWallet.Api/appsettings.json` to match your instance), with your Windows user allowed to create/drop databases.
3. **`dotnet-ef` 10.0.16** global tool.
4. **Node.js 22** (tested with v22.24.0) and **npm** (tested with 10.9.9).
5. (Optional, for `npm test`) **Google Chrome** installed locally.

Install / verify `dotnet-ef`:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.16
# If already installed:
dotnet tool update --global dotnet-ef --version 10.0.16
dotnet ef --version
```

---

## 4. Database Setup and Migrations

### Connection String

In `backend/EmployeeWallet.Api/appsettings.json`:

```json
"DefaultConnection": "Server=.\\SQLEXPRESS;Database=EmployeeWalletDb;Trusted_Connection=True;TrustServerCertificate=True;"
```

### Migrations (exactly two)

| Order | Migration | What it does |
|---|---|---|
| 1 | `20261229071603_InitialCreate` | Creates `Users`, `Wallets` (without `Status`), and `Transactions` tables, all check constraints (except `CK_Wallets_Status`), unique/non-unique indexes, and seeds 1 admin + 5 employees + their wallets. |
| 2 | `20261229071815_AddWalletStatus` | Adds `Status` (`nvarchar(10)`, `NOT NULL`, `defaultValue: "Active"`) to `Wallets` and adds `CK_Wallets_Status` (`[Status] IN ('Active', 'Frozen')`). Because of the database default `'Active'`, all already-existing seeded wallets automatically become `Active`. |

> Note on EF Core string-enum default: the model uses `.HasDefaultValue(WalletStatus.Active).HasSentinel((WalletStatus)(-1))` so EF Core omits `Status` from inserts that do not explicitly set it, letting the SQL Server default `'Active'` apply cleanly without sentinel warnings.

### Commands

From the repository root (`EmployeeWallet/`):

```powershell
# (Optional) Drop existing database for a completely fresh start
sqlcmd -S ".\SQLEXPRESS" -E -C -Q "IF DB_ID('EmployeeWalletDb') IS NOT NULL BEGIN ALTER DATABASE EmployeeWalletDb SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE EmployeeWalletDb; END"

# List migrations (should show exactly 2)
dotnet ef migrations list --project backend/EmployeeWallet.Api

# Create the database and apply both migrations
dotnet ef database update --project backend/EmployeeWallet.Api
```

Verify database state with `sqlcmd`:

```powershell
sqlcmd -S ".\SQLEXPRESS" -E -C -d EmployeeWalletDb -Q "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId; SELECT w.Id, u.Username, w.Balance, w.Status FROM Wallets w JOIN Users u ON u.Id = w.UserId ORDER BY w.Id;"
```

You should see 2 applied migrations and 6 wallets, all with `Status = Active` (admin `0.00`, five employees `10000.00`).

> **Automatic migration on startup:** `Program.cs` also calls `db.Database.Migrate()` inside a startup scope. This makes running a fresh clone effortless and is safe with multiple API instances because EF Core serializes migrators using the SQL Server `__EFMigrationsLock` application lock.

---

## 5. Build and Run the Backend

From the repository root:

```powershell
# Restore and build everything (API + test console app)
dotnet restore EmployeeWallet.slnx
dotnet build EmployeeWallet.slnx

# Run the API (default launchSettings URL is http://localhost:5026)
dotnet run --project backend/EmployeeWallet.Api
# Equivalent explicit command:
# dotnet run --project backend/EmployeeWallet.Api --urls http://localhost:5026
```

- **Swagger UI:** <http://localhost:5026/swagger>
- **Swagger JSON:** <http://localhost:5026/swagger/v1/swagger.json>
- **Using Swagger with JWT:**
  1. Open `POST /api/auth/login`, try it with `{"username": "alice", "password": "Employee@123"}`.
  2. Copy the `token` value from the response.
  3. Click the green **Authorize** button at the top right of Swagger UI, paste the token (no `Bearer ` prefix needed), and click **Authorize**.
  4. You can now call protected endpoints such as `GET /api/wallet/balance` or `POST /api/wallet/transfer`.

The API runs over **HTTP only** locally (no HTTPS redirect) so local testing and CORS stay simple.

---

## 6. Running the Angular Frontend

Open a second terminal:

```powershell
cd frontend
npm ci          # clean install from package-lock.json (or: npm install)
npm start       # runs ng serve on http://localhost:4200
```

> **Tip (Windows):** Stop `npm start` (`ng serve`) with `Ctrl+C` in its terminal before running `npm ci` again. If `npm ci` ever reports `EPERM: operation not permitted, unlink ... esbuild.exe`, a previous dev-server or build process is still running — close leftover `node`/`ng serve`/`esbuild` processes and re-run `npm ci`.

Open **<http://localhost:4200>** in your browser. Make sure the backend is running on `http://localhost:5026` (configured in `frontend/src/app/auth.service.ts` as `API_BASE_URL` and in CORS policy `FrontendPolicy` in `Program.cs`).

Build production bundle:

```powershell
cd frontend
npm run build
# Output: frontend/dist/employee-wallet-frontend
```

Run Angular unit tests (Karma + Jasmine, headless Chrome):

```powershell
cd frontend
$env:CHROME_BIN = "C:\Program Files\Google\Chrome\Application\chrome.exe"
npm test -- --watch=false --browsers=ChromeHeadless
```

---

## 7. Test Logins (Seeded Accounts)

Seeded by EF Core `HasData` in migration 1. Passwords are hashed with PBKDF2-SHA256 (100,000 iterations, 16-byte salt, 32-byte hash).

| Username | Password | Role | Wallet Id | Starting Balance | Can do |
|---|---|---|---|---|---|
| `admin` | `Admin@123` | Admin | 1 | `0.00` | View all wallets, top-up any wallet, freeze/activate wallets, view own balance & history |
| `alice` | `Employee@123` | Employee | 2 | `10000.00` | Balance, transfer to other employees, own history with filters & pagination |
| `bob` | `Employee@123` | Employee | 3 | `10000.00` | Same employee features |
| `charlie` | `Employee@123` | Employee | 4 | `10000.00` | Same employee features |
| `diana` | `Employee@123` | Employee | 5 | `10000.00` | Same employee features |
| `ethan` | `Employee@123` | Employee | 6 | `10000.00` | Same employee features |

---

## 8. API Endpoints Summary

All protected endpoints expect header `Authorization: Bearer <token>`. Error responses use a consistent JSON shape: `{ "status": 400, "code": "SOME_CODE", "error": "Human readable message" }` (plus `errors` for field validation errors).

| Method | Route | Role | Body / Query | Success |
|---|---|---|---|---|
| `POST` | `/api/auth/login` | Anonymous | `{ "username", "password" }` | `200` `{ token, expiresAtUtc, userId, username, fullName, role }` (`401` on bad credentials) |
| `GET` | `/api/wallet/balance` | Authenticated | — | `200` `{ walletId, userId, username, fullName, balance, status }` |
| `POST` | `/api/wallet/transfer` | Employee | `{ "receiverUsername", "amount", "requestId" }` | `200` `TransactionResultResponse` (`400` on business/validation failure, `409` if `requestId` reused with different details) |
| `GET` | `/api/wallet/recipients` | Employee | — | `200` `[{ userId, username, fullName }]` |
| `GET` | `/api/wallet/history` | Authenticated | Query: `fromDate` (`yyyy-MM-dd`), `toDate` (`yyyy-MM-dd`), `page` (default 1), `pageSize` (default 10, max 100) | `200` `{ items, page, pageSize, totalCount, totalPages }` |
| `GET` | `/api/admin/wallets` | Admin | — | `200` list of all wallets |
| `POST` | `/api/admin/wallets/{walletId}/top-up` | Admin | `{ "amount", "requestId"? }` | `200` `TransactionResultResponse` (top-up `requestId` optional; generated if omitted) |
| `POST` | `/api/admin/wallets/{walletId}/freeze` | Admin | Empty body `{}` | `200` updated `WalletBalanceResponse` |
| `POST` | `/api/admin/wallets/{walletId}/activate` | Admin | Empty body `{}` | `200` updated `WalletBalanceResponse` |

Example transfer request:

```json
{
  "receiverUsername": "bob",
  "amount": 150.50,
  "requestId": "a1b2c3d4-1111-4222-8333-444455556666"
}
```

Note: there is **no sender field** in the request body. The sender is always read from the JWT `sub` claim.

---

## 9. Running the Parallel Safety Tests (Console App)

`tests/EmployeeWallet.TransferTests` is a console app (not MSTest/xUnit, so run it with `dotnet run`, not `dotnet test`).

```powershell
# From repository root. Stop manually running API instances on 5026/5027 first,
# or leave them running (the test runner reuses healthy instances it finds).
dotnet run --project tests/EmployeeWallet.TransferTests
```

What it does automatically:
1. Builds `EmployeeWallet.Api`.
2. Ensures **two API instances** are running at `http://localhost:5026` and `http://localhost:5027` (starts any that are down, logs them to `%TEMP%\api-instance-1.log` and `%TEMP%\api-instance-2.log`, and stops only the processes it started when finished).
3. Logs in via HTTP, then runs **four scenarios with 20 parallel HTTP requests each** (spread across both API instances and launched simultaneously on dedicated threads via a start gate):
   - **Scenario 1 — No overspend:** Charlie balance set to ₹4,000; 20 parallel transfers of ₹500 to Diana → exactly 8 succeed (HTTP 200), 12 fail (HTTP 400). Verifies Charlie = ₹0.00, Diana = ₹14,000.00 via **both API and direct SQL**, DB row count = 8, and money conserved.
   - **Scenario 2 — Daily limit holds:** Charlie balance set to ₹50,000; 20 parallel transfers of ₹1,000 to Diana → exactly 10 succeed, 10 fail with `DAILY_LIMIT_EXCEEDED` (`400`). Verifies IST-day transfer sum = ₹10,000.00, Charlie = ₹40,000.00, Diana = ₹20,000.00.
   - **Scenario 3 — Same request ID transfers once:** 20 parallel identical requests with one shared `RequestId` → all 20 return HTTP 200 with the **same `transactionId`** (1 `isDuplicate=false`, 19 `isDuplicate=true`), exactly 1 DB row. Then a request with the **same `RequestId` but different amount** on both instances returns **409 Conflict** and balances do not change.
   - **Scenario 4 — A ↔ B no deadlocks:** 10 Alice→Bob and 10 Bob→Alice transfers of ₹500 sent simultaneously across both instances → all 20 return HTTP 200 with **0 deadlocks/timeouts/500s**, Alice = ₹10,000.00, Bob = ₹10,000.00, 20 committed DB rows.
4. Prints `PASS`/`FAIL` per scenario with **final balances** (API and DB), a final summary, and exits with code `0` if all pass or `1` if any fail.

> **Warning:** The test console app runs `DELETE FROM Transactions` and resets `Wallets` balances/status between scenarios against `EmployeeWalletDb` so results are repeatable. Run it only against a local development/test database. Stop it after completion and re-run `dotnet ef database update` on a freshly dropped DB if you want pristine seed data again.

---

## 10. Design Decisions

### Money safety and concurrency
- **Database-level row locking (`UPDLOCK, ROWLOCK`) — safe across multiple API instances:**
  - In-memory locks would only protect a single process, so all concurrency control happens inside **one SQL Server database transaction** per transfer/top-up.
  - Before touching balances, both wallet rows (sender and receiver) are locked **one row at a time, lowest `Wallet.Id` first** using explicit SQL:
    ```sql
    SELECT * FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE Id = @p0
    ```
    Locked in ascending `Id` order, two opposite transfers (Alice→Bob and Bob→Alice) always acquire Wallet #2 before Wallet #3, so they **cannot form a circular wait (deadlock)**.
  - EF Core raw SQL via `FromSqlRaw` is executed inside the explicit transaction and tracked by EF, so updates to the locked `Wallet` entities are saved atomically.
- **All checks happen AFTER acquiring the locks (exact required order):**
  1. **Request ID check:** Look up `(SenderId, RequestId)` in `Transactions`. If found and `Amount`, `ReceiverId`, and `Type` match → return the original transaction result (`isDuplicate: true`) without moving money. If any detail differs → throw **HTTP 409** (`IDEMPOTENCY_CONFLICT`) and roll back.
  2. **Wallet status check:** Both sender and receiver wallets must be `Active`. Frozen sender → `SENDER_WALLET_FROZEN`; frozen receiver → `RECEIVER_WALLET_FROZEN` (HTTP 400).
  3. **Balance check:** `senderWallet.Balance >= amount`, otherwise HTTP 400 (`INSUFFICIENT_BALANCE`).
  4. **Daily limit check (₹10,000 IST calendar day):** Sum today's `Type == 'Transfer'` transactions for `SenderId` where `CreatedAtUtc` falls within the IST day's UTC bounds (`00:00 IST = previous day 18:30 UTC` to next `00:00 IST`). IST is a fixed `UTC+05:30` offset with no daylight saving. Top-ups do not count toward the transfer limit.
- **Why `SUM` after lock is safe under `READ_COMMITTED_SNAPSHOT`:** EF Core enables `READ_COMMITTED_SNAPSHOT` on SQL Server when creating the database. Snapshot reads could otherwise let two concurrent transactions both read an old sum, but because the sender's wallet row is held with an **exclusive `UPDLOCK` to transaction commit** and that lock is taken *before* the sum is read, concurrent sends from the same sender execute strictly one after another. The sum query therefore always sees all previously committed transfers from that sender.
- **Database uniqueness backstop:** Unique index `UX_Transactions_SenderId_RequestId` on `(SenderId, RequestId)` guarantees a given sender can never have two rows with the same `RequestId`. A `DbUpdateException` catch for SQL error `2627`/`2601` rolls back and fetches the winner's committed row as an extra safety net.
- **One transaction for debit + credit + record:** `_context.Database.BeginTransactionAsync()` wraps balance updates and `_context.Transactions.Add(...)`, saved with one `SaveChangesAsync` and committed once. Any business exception rolls everything back.
- **Database-enforced invariants (EF Core Code First constraints):**
  - `CK_Wallets_Balance_NonNegative` (`[Balance] >= 0`)
  - `CK_Transactions_Amount_Positive` (`[Amount] > 0`)
  - `CK_Transactions_NoSelfTransfer` (`[Type] <> 'Transfer' OR [SenderId] <> [ReceiverId]`)
  - `CK_Wallets_Status` (`[Status] IN ('Active', 'Frozen')`), `CK_Users_Role` (`[Role] IN ('Admin', 'Employee')`), `CK_Transactions_Type` (`[Type] IN ('Transfer', 'TopUp')`)
  - Column types `decimal(18,2)` for `Balance` and `Amount`, `datetime2` for `CreatedAtUtc`.
  - Application also validates amount `> 0`, at most **2 decimal places**, and `<= decimal(18,2)` max.
  - Unique indexes: `UX_Users_Username`, `UX_Wallets_UserId` (one wallet per user), `UX_Transactions_SenderId_RequestId`. Non-unique indexes on `(SenderId, CreatedAtUtc)` and `(ReceiverId, CreatedAtUtc)` keep history queries and date filters fast.
- **Sender from JWT only:** `User.GetUserId()` reads the `sub` claim from the validated JWT. Nothing in the request body can spoof a sender.
- **Freeze/activate also takes row locks:** `SetWalletStatusAsync` uses the same `UPDLOCK` lock inside a transaction, so an in-flight transfer completes before status changes, and new transfers see the new status.
- **History pagination and filtering in SQL:** Date filters (`fromDate`, `toDate` interpreted as IST calendar days, inclusive of `toDate`) and `CountAsync` + `OrderByDescending(CreatedAtUtc).ThenByDescending(Id)` + `Skip`/`Take` run on SQL Server, never loading all rows into memory. History shows transactions where the user is either sender or receiver (`TopUp` received by an employee shows as `Type: TopUp`, `Direction: Received`).

### Simple, readable architecture (no CQRS, no repository pattern)
- Controllers (`AuthController`, `WalletController`, `AdminController`) handle HTTP concerns, roles, and mapping only.
- `WalletService` contains all wallet business logic directly using `AppDbContext`. `TokenService` creates JWTs. There are no MediatR handlers, no generic repositories, and no wrappers over EF Core (`AppDbContext` is already a unit of work).
- Passwords hashed with `PasswordHasher` (`Rfc2898DeriveBytes.Pbkdf2`, SHA256, 100,000 iterations). Fixed salts in `HasData` keep seed hashes deterministic so generating migrations never churns seed rows.
- Roles (`Admin`, `Employee`), wallet `Status` (`Active`, `Frozen`), and transaction `Type` (`Transfer`, `TopUp`) are stored as **strings** in SQL for readability, enforced by `CHECK` constraints.
- JWT configuration: symmetric HMAC-SHA256 key from config, `Issuer`/`Audience` validated, 120-minute expiry, `MapInboundClaims = false` with `NameClaimType = "unique_name"` and `RoleClaimType = "role"`.
- Validation: DataAnnotations on plain DTO classes (`[Required]`, `[StringLength]`, `[Range]`) + custom `InvalidModelStateResponseFactory` returning consistent JSON. Business rules use `AppException` with status codes.
- Global error handling: `GlobalExceptionFilter` maps `AppException` to its status code (logging warnings), `UnauthorizedAccessException` to 401, and everything else to a logged 500 without leaking stack traces.
- Logging: `ILogger<T>` logs logins, failed logins, successful transfers/top-ups with IDs and amounts, idempotent replays, status changes, and business rule rejections.
- CORS: named policy `FrontendPolicy` allows `http://localhost:4200` and `https://localhost:4200`.
- Swagger UI: Swashbuckle with `OpenApiSecurityScheme` HTTP Bearer so the **Authorize** button works out of the box.

### Angular choices
- Angular 18 **standalone components** with `provideHttpClient(withInterceptors([authInterceptor]))` and `provideRouter`.
- **Transfer retry safety (`transfer.component.ts`):** `requestId` is generated once per component instance / new-transfer action (`crypto.randomUUID()`). Submitting, retrying after network/server errors, or clicking Submit again all reuse the **same `requestId`**. Only clicking **New Transfer** generates a fresh one.
- JWT is stored in `localStorage` (with client-side expiry check), attached via `authInterceptor`, and cleared on logout or `401`.
- Route guards (`authGuard`, `employeeGuard`) protect screens by login state and role; backend `[Authorize(Roles = ...)]` independently enforces roles on every request.

---

## 11. Assumptions

1. **Transfer direction and participants:** Per requirement 3 ("An employee can transfer money to another employee, but not to themselves"), only `Employee` role users can call `/api/wallet/transfer`, and transfers are only allowed between distinct employee users (not to/from the `admin` account). Admin manages wallets via top-up and freeze/activate.
2. **Top-up source of funds:** An admin top-up credits the target wallet directly (money comes from outside the employee wallet system, e.g., company treasury). The admin's user `Id` is recorded in `Transactions.SenderId` for audit and per-admin `RequestId` uniqueness, and the admin's own wallet balance is not debited.
3. **Frozen wallets and top-ups:** Requirement says a frozen wallet cannot *receive* money. A top-up is receiving money, so topping up a frozen wallet is rejected with HTTP 400 (`WALLET_FROZEN`). Top-up to an active wallet is allowed for admin.
4. **Duplicate `RequestId` payload comparison:** Two requests are considered identical replays when sender, `requestId`, `Type`, `Amount`, and `ReceiverId` match. Same `requestId` with a different recipient username (that resolves to a different user Id) or different amount returns 409. Duplicate scope is **per sender** (unique index on `(SenderId, RequestId)`), so Bob and Alice can both use `requestId = "1"` independently without conflict.
5. **Initial balances:** Seed employees start with ₹10,000.00 in their wallets so transfers can be tested immediately after setup without first requiring an admin top-up; admin wallet starts at ₹0.00. All balances are `Active` after migration 2.
6. **Date filter interpretation:** `fromDate` and `toDate` query parameters are calendar dates in **IST** (matching the IST daily limit rule). Both endpoints are inclusive (`toDate` covers up to 23:59:59.999 IST).
7. **Currency and decimals:** Amounts are in Indian Rupees (₹), max 2 decimal places. Floating-point numbers are never used for persisted money (`decimal` in C#, `decimal(18,2)` in SQL). Angular's number input is validated for max 2 decimal places on both client and server.
8. **Local dev secrets:** `Jwt:Key` and test passwords are committed in `appsettings.json` / seed data for local evaluation only.
9. **Time zone:** IST (`Asia/Kolkata`, fixed `UTC+05:30`) is used for the daily limit and history date filtering regardless of the server's local time zone; all timestamps are persisted in UTC.

---

## 12. Incomplete / Not Included Items

- **Part B (optional in `task.pdf`) was intentionally skipped** as instructed:
  - Transaction reversal by admin (reverse once without deleting history) — not implemented.
  - Background service for daily transaction summary — not implemented.
  - Unit-test project (`dotnet test` xUnit/NUnit/MSTest) for transfer rules — not included; transfer and concurrency rules are instead exercised by the console integration test app (`tests/EmployeeWallet.TransferTests`).
- **Angular automated tests:** Karma/Jasmine is configured and `app.component.spec.ts` passes, but comprehensive component/E2E test files are not committed (screens were verified live via a headless Chrome script during development).
- **No refresh tokens or server-side token revocation:** Logging out deletes the token in the browser; an already issued JWT remains valid until its 120-minute expiry (standard stateless JWT trade-off).
- **No login rate limiting or account lockout** after repeated failed passwords.
- **Admin wallet list is unpaginated** (`GET /api/admin/wallets` returns all wallets) — fine for the small company user count.
- **No HTTPS / production hardening:** Runs on local HTTP; production deployment would need HTTPS, a rotated JWT key from secrets management, and a dedicated database migration step rather than startup `Migrate()`.

---

## 13. Submission Notes

- Source code, the two migration files (+ model snapshot), and this `README.md` are all committed in the local Git repository (branch `master`).
- Nothing is pushed to a remote; `task.pdf` is excluded from version control.
