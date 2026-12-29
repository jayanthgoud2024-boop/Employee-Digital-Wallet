# EXPLAIN — Employee Digital Wallet in Simple English

This file explains **how a money transfer works step by step** and **what every important file does**, in plain, simple English.

---

## 1. The Big Picture

Think of the system like a company cashier's office:

- Every user has **one account** (login details and role: `Admin` or `Employee`) and **one wallet** (balance and status: `Active` or `Frozen`).
- Every time money moves, one row is written to a **ledger book** called `Transactions`. That row records who sent it, who received it, how much, when, whether it was a `Transfer` or a `TopUp`, and the **receipt number (`RequestId`)**.
- **Golden rule:** The balance in a wallet and the ledger entries must **always match**. We never update a balance without writing the ledger row, and we never write the ledger row without updating the balance.

The system has three parts that talk to each other:

1. **Angular frontend (`frontend/`)** — what the user sees in the browser. Sends HTTP requests with a JWT token.
2. **.NET Web API (`backend/`)** — checks permissions and business rules and talks to SQL Server.
3. **SQL Server database (`EmployeeWalletDb`)** — stores users, wallets, and transactions, and enforces row locks and unique indexes.

---

## 2. Login and JWT (How the Server Knows Who You Are)

1. You type your username and password on the Angular **Login** screen.
2. The browser sends `POST /api/auth/login` to the API.
3. `AuthController` looks up the user in `Users` and checks the password hash with `PasswordHasher` (PBKDF2 — it hashes what you typed with your saved salt and compares; the real password is never stored).
4. If correct, `TokenService` creates a signed **JWT** (a tamper-proof ID card). It contains:
   - `sub` → your user ID (e.g. `2` for Alice),
   - `unique_name` → your username (`alice`),
   - `role` → `Employee` or `Admin`,
   - an expiry time (2 hours).
5. Angular saves that token in the browser and attaches `Authorization: Bearer <token>` to every later API request.
6. On every protected request, the API checks the token's signature and expiry. `[Authorize(Roles = "Employee")]` or `[Authorize(Roles = "Admin")]` blocks users who do not have the right role (returns `403`). No token or a bad token returns `401`.

**Important:** When Alice transfers money, the server finds *who is sending* by reading `sub` from her **JWT**, **never from the request body**. So nobody can pass `"senderUsername": "bob"` in JSON and steal Bob's money.

---

## 3. A Transfer Step-by-Step (Alice Sends ₹150.50 to Bob)

Suppose Alice (`User.Id = 2`, `Wallet.Id = 2`) wants to send ₹150.50 to Bob (`User.Id = 3`, `Wallet.Id = 3`).

### Step A — In Angular (Browser)
File: `frontend/src/app/pages/transfer/transfer.component.ts`

1. When Alice opens the **Transfer** screen, Angular creates **one `requestId`** (a random UUID like `"6f3..."`) and shows it on screen. Think of it like pre-printing a **receipt number** on a cheque before handing it in.
2. Alice picks `bob`, enters `150.50`, and clicks **Send Transfer**.
3. Angular sends:
   ```http
   POST http://localhost:5026/api/wallet/transfer
   Authorization: Bearer <alice's token>
   Content-Type: application/json

   { "receiverUsername": "bob", "amount": 150.5, "requestId": "6f3..." }
   ```
4. **What if something goes wrong or she clicks Retry?**
   - Angular keeps **the exact same `requestId`** (`6f3...`) and sends it again.
   - Only if Alice clicks **"New Transfer (New Request ID)"** does Angular make a brand-new `requestId`.

### Step B — Controller (`WalletController.cs`)
- `[Authorize(Roles = "Employee")]` runs first. If a non-employee or anonymous caller tries, they get `401`/`403` here.
- `User.GetUserId()` reads Alice's real user ID (`2`) from the JWT.
- The controller calls `_walletService.TransferAsync(2, request, ct)`. That's all controllers do — they pass work to the service.

### Step C — Service (`WalletService.cs`) — The Heart of Money Safety

**C1. Quick checks before opening a transaction**
- Reject amount `<= 0`, more than 2 decimal places, or unreasonably large amounts.
- Reject blank `RequestId` or missing receiver.
- Check that `receiverUsername` (`bob`) exists and is an `Employee` (not an admin).
- Check `receiver.Id != senderUserId` — you cannot transfer to yourself (`SELF_TRANSFER`, HTTP 400).
- Look up the two wallet IDs (`2` for Alice, `3` for Bob).

**C2. Open ONE database transaction**
- `BeginTransactionAsync()` starts a SQL Server transaction.
- From this moment, **either everything commits together, or everything rolls back together**. A balance change without a `Transactions` row can never be left behind.

**C3. Lock the wallet rows — one by one, lowest Wallet Id first**
- Instead of locking Alice (`#2`) first just because she clicked Send, the code sorts the wallet IDs in ascending order: `[2, 3]`.
- It runs, in order:
  ```sql
  SELECT * FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE Id = 2
  SELECT * FROM Wallets WITH (UPDLOCK, ROWLOCK) WHERE Id = 3
  ```
- **What does `UPDLOCK, ROWLOCK` mean in plain English?** "Nobody else is allowed to change this row until I finish my transaction."
- **Why lowest `Id` first (and always the same order)?**
  - Imagine Alice→Bob and Bob→Alice happening at the exact same millisecond on **two different API instances**.
  - If each locked its *own* wallet first, Alice's transaction would hold Wallet 2 and wait for Wallet 3, while Bob's transaction held Wallet 3 and waited for Wallet 2. That is a **deadlock** — two people in a hallway each blocking the only doorway.
  - Because **both** transactions lock Wallet `2` before Wallet `3`, one transaction simply goes first and the other waits politely in line. When the first one commits, the second one goes. **No deadlock.** Because the locks are in SQL Server, it works **even with 10 API instances running on different machines**.

**C4. After locking, run the four checks in exact order**
All of these run while the locks are held, so nobody can jump in between them:

1. **Check Request ID (Have I already done this exact receipt?)**
   - Look in `Transactions` for a row with `SenderId = 2` and `RequestId = "6f3..."`.
   - **Found, and same amount + same receiver:** This is a retry of something we already completed! Commit (releasing locks) and return the **original transaction** with `isDuplicate: true`. **Balances are NOT changed again.**
   - **Found, but different amount or different receiver:** Someone reused the receipt number for a different payment! Return **HTTP 409 Conflict** (`IDEMPOTENCY_CONFLICT`) and roll back.
   - **Not found:** Continue.
2. **Check Wallet Status (Frozen?)**
   - Sender must be `Active` (frozen sender cannot send). Receiver must be `Active` (frozen receiver cannot receive).
   - If either is `Frozen`, throw `AppException` → transaction rolls back → HTTP 400.
3. **Check Balance (Enough money?)**
   - Is `senderWallet.Balance >= 150.50`? Because Alice's row is locked, **nobody can spend her money while we check**. If yes, safe to deduct. If not, roll back with `INSUFFICIENT_BALANCE` (HTTP 400).
4. **Check Daily Limit (₹10,000 per IST day)**
   - Work out today's start and end in **India Standard Time (UTC+5:30)** and convert to UTC.
   - Run `SUM(Amount)` of Alice's `Transfer` rows in `Transactions` for that day.
   - Because we hold Alice's wallet lock and already checked earlier rows *inside their locks*, no other transaction from Alice can be adding to that sum at the same time.
   - If `alreadySentToday + 150.50 > 10000`, reject with `DAILY_LIMIT_EXCEEDED` (HTTP 400).

**C5. Debit, Credit, and Write the Record — Together**
- `senderWallet.Balance -= 150.50` (Alice's balance goes down).
- `receiverWallet.Balance += 150.50` (Bob's balance goes up).
- Add a new `Transaction` row (`SenderId = 2`, `ReceiverId = 3`, `Amount = 150.50`, `Type = Transfer`, `RequestId = "6f3..."`, `CreatedAtUtc = now`).
- `SaveChangesAsync()` sends the two `UPDATE Wallets` statements and one `INSERT INTO Transactions` statement to SQL Server inside our open transaction.
- `CommitAsync()` makes them permanent **all at once**, and releases the locks.
- A backup safety net also exists: a unique index on `(SenderId, RequestId)` means even a freak race cannot insert two identical request IDs for the same sender.

### Step D — Back to Angular
- Angular gets `200 OK` with the transaction details and shows **"Transfer successful!"** and Alice's new balance.
- If Alice clicks **Retry** now, steps C1–C3 run, and **C4 step 1 (Request ID check)** immediately sees the receipt and returns the original transaction — so Bob receives ₹150.50 **only once**.

---

## 4. Other Flows (Short and Simple)

- **Admin Top-Up (`TopUpAsync` in `WalletService.cs`):**
  1. Admin opens `POST /api/admin/wallets/{walletId}/top-up` with `{ amount, requestId? }` (Admin role required).
  2. Service starts one transaction, locks **that one wallet row** with `UPDLOCK, ROWLOCK`.
  3. Checks `RequestId` for idempotency (same receipt + same details → return original, no double credit; different details → 409).
  4. Checks wallet is `Active` — a frozen wallet cannot receive money, even from admin.
  5. Adds `amount` to `wallet.Balance` and inserts a `Transactions` row with `Type = 'TopUp'`, `SenderId = admin's user Id`, `ReceiverId = wallet owner's user Id`, all in one commit. The admin's personal wallet balance is not reduced.

- **Freeze / Activate (`SetWalletStatusAsync`):**
  - Admin calls `.../freeze` or `.../activate` (`AdminController` → `WalletService`).
  - Locks the wallet row first, sets `Status` to `Frozen` or `Active`, saves, commits.
  - Locking first means: if a transfer is halfway through, freeze waits for it to finish; any transfer starting *after* the freeze sees `Frozen` and is rejected.

- **History with Filters and Pagination (`GetHistoryAsync`):**
  - Filters rows where you are `SenderId` **or** `ReceiverId` (so you see money you sent and money you received, including admin top-ups).
  - `fromDate` / `toDate` (IST days) filter `CreatedAtUtc`.
  - `CountAsync()` asks SQL Server how many total rows match, and `Skip((page-1)*pageSize).Take(pageSize)` asks SQL Server for just that one page. Your browser never downloads thousands of rows at once.

---

## 5. What Each File Does

### Backend (`backend/EmployeeWallet.Api/`)

| File / Folder | What it does (simple English) |
|---|---|
| `Program.cs` | App startup and wiring: registers controllers, `AppDbContext`, JWT auth, authorization, CORS (`http://localhost:4200`), Swagger + JWT Authorize button, global error filter, services. Also runs `db.Database.Migrate()` on startup so tables are always up to date. |
| `appsettings.json` | Configuration values: SQL Server connection string (`.\SQLEXPRESS`, DB `EmployeeWalletDb`), JWT key/issuer/audience/expiry, and logging levels. |
| `EmployeeWallet.Api.csproj` | Backend project file: targets `.NET 10`, lists NuGet packages (EF Core SqlServer/Design 10.0.16, JwtBearer 10.0.16, Swashbuckle 10.0.1, etc.). |
| `Properties/launchSettings.json` | Default local run profile (`http://localhost:5026`, `Development` environment). |
| `Models/User.cs`, `UserRole.cs` | `User` entity (`Id`, `Username`, `FullName`, `PasswordHash`, `PasswordSalt`, `Role`, `Wallet`) and the role enum (`Admin`, `Employee`). |
| `Models/Wallet.cs`, `WalletStatus.cs` | `Wallet` entity (`Id`, `UserId`, `Balance`, `Status`) and wallet status enum (`Active`, `Frozen`). |
| `Models/Transaction.cs`, `TransactionType.cs` | `Transaction` entity (`Id`, `SenderId`, `ReceiverId`, `Amount`, `Type`, `RequestId`, `CreatedAtUtc`) and type enum (`Transfer`, `TopUp`). |
| `Data/AppDbContext.cs` | EF Core database model. Defines `DbSet`s, column lengths/types (`decimal(18,2)`), enum-to-string conversions, **check constraints** (`Balance >= 0`, `Amount > 0`, no self-transfer, valid status/role/type), **indexes** (unique username, unique wallet-per-user, unique `(SenderId, RequestId)`, history indexes), and **seed data** (1 admin + 5 employees + 6 wallets). |
| `Data/PasswordHasher.cs` | Static helpers to hash passwords with PBKDF2-SHA256 (100,000 iterations, random 16-byte salt) and verify a password against a stored hash and salt. |
| `Migrations/20261229071603_InitialCreate.cs` (+ `.Designer.cs`) | **Migration 1:** creates `Users`, `Wallets` (no `Status` yet), `Transactions` tables with constraints/indexes and inserts seed users/wallets. |
| `Migrations/20261229071815_AddWalletStatus.cs` (+ `.Designer.cs`) | **Migration 2:** adds `Status` column to `Wallets` with SQL default `'Active'` (so existing wallets automatically become `Active`) and adds `CK_Wallets_Status`. |
| `Migrations/AppDbContextModelSnapshot.cs` | EF Core's snapshot of the current model (used when generating future migrations). |
| `Dtos/AuthDtos.cs` | `LoginRequest` (validated fields) and `LoginResponse` (token, expiry, user info). |
| `Dtos/WalletDtos.cs` | Request/response shapes for transfer, top-up, balance, recipients, history items, and paged results (`PagedResponse<T>`). Plain classes with `[Required]`/`[Range]`/`[StringLength]`. |
| `Services/TokenService.cs` | Creates signed JWT tokens containing user ID (`sub`), username (`unique_name`), full name, and `role`. |
| `Services/WalletService.cs` | **All money and wallet logic:** balance lookup, recipient list, transfer (transaction + `UPDLOCK` row locks in Id order + 4 ordered checks + debit/credit/insert + idempotency/409), top-up, freeze/activate with row lock, and server-side paginated/filtered history. |
| `Controllers/AuthController.cs` | `POST /api/auth/login` endpoint — verifies password and returns a JWT (or `401`). |
| `Controllers/WalletController.cs` | Endpoints under `api/wallet`: `balance`, `transfer` (Employee only), `recipients` (Employee only), `history`. Reads caller ID from JWT. |
| `Controllers/AdminController.cs` | Endpoints under `api/admin` (Admin role only): `wallets` list, `{walletId}/top-up`, `{walletId}/freeze`, `{walletId}/activate`. |
| `Extensions/ClaimsPrincipalExtensions.cs` | Helper `GetUserId()` that reads your user ID from the JWT `sub` claim. |
| `Errors/AppException.cs` | Custom exception carrying an HTTP status code and machine-readable `Code` (e.g. `409` + `IDEMPOTENCY_CONFLICT`) so business rules return clean messages. |
| `Middleware/GlobalExceptionFilter.cs` | Catches all exceptions from controllers. `AppException` → its status code + message (logged as warning); `UnauthorizedAccessException` → 401; anything unexpected → logged error + safe `500` JSON. |

### Tests (`tests/EmployeeWallet.TransferTests/`)

| File | What it does |
|---|---|
| `EmployeeWallet.TransferTests.csproj` | Console app project targeting `.NET 10` with `Microsoft.Data.SqlClient` so it can also query SQL Server directly to double-check API results. |
| `Program.cs` | Builds the API, starts (or reuses) **two API instances** on ports `5026` and `5027`, and runs 4 scenarios of **20 truly parallel HTTP requests** each (no overspend, daily limit, same request ID idempotency + 409 check, A↔B deadlock-free transfers). Verifies balances and row counts via **both API calls and direct SQL**, prints `PASS`/`FAIL` and final balances, returns exit code `0` on all-pass. |

### Frontend (`frontend/src/app/`)

| File | What it does |
|---|---|
| `app.config.ts` | Registers Angular router and `HttpClient` with `authInterceptor`. |
| `app.routes.ts` | URL routes: `/login`, `/balance`, `/transfer` (employee guard), `/history`, default redirect to `/balance`. |
| `app.component.ts` / `.html` / `.css` | App shell: top navigation bar (Balance, Transfer for employees, History, current user label, Logout button) and `<router-outlet>` where pages appear. |
| `auth.service.ts` | Holds logged-in user/token state, calls `/api/auth/login`, saves/removes token in `localStorage`, checks token expiry. Also defines `API_BASE_URL = 'http://localhost:5026'`. |
| `api.service.ts` | Typed HTTP calls to all backend endpoints (`getBalance`, `getRecipients`, `transfer`, `getHistory`, `getAdminWallets`, `topUp`, `freezeWallet`, `activateWallet`). |
| `auth.interceptor.ts` | Automatically attaches `Authorization: Bearer <token>` to outgoing API requests and logs out/redirects to `/login` on `401`. |
| `auth.guard.ts` | `authGuard` (must be logged in) and `employeeGuard` (must be an employee) so users cannot open screens they are not allowed to use. |
| `uuid.ts` | Generates `requestId` strings using `crypto.randomUUID()` (with a fallback). |
| `models.ts` | TypeScript interfaces matching the backend's JSON shapes. |
| `pages/login/login.component.ts` + `.html` | Login screen: username/password form, error alert, and clickable demo credential chips. |
| `pages/balance/balance.component.ts` + `.html` | Balance screen: shows wallet balance and `Active`/`Frozen` badge. For Admin, also renders the all-wallets table with top-up inputs and freeze/activate buttons. |
| `pages/transfer/transfer.component.ts` + `.html` | Transfer screen: recipient dropdown, amount validation, generates **one `requestId`** and **reuses it on every retry**, shows clear success/duplicate/error messages, and only generates a new ID when "New Transfer" is clicked. |
| `pages/history/history.component.ts` + `.html` | History screen: `fromDate`/`toDate` date filters, page-size dropdown, Previous/Next pagination controls (server-side paging), and dates formatted in IST. |
| `styles.css` | Shared page styling (cards, buttons, tables, badges, alerts, forms). |

### Root Files

| File | What it does |
|---|---|
| `EmployeeWallet.slnx` | .NET 10 XML solution file grouping `backend/EmployeeWallet.Api` and `tests/EmployeeWallet.TransferTests` so `dotnet build EmployeeWallet.slnx` builds both. |
| `.gitignore` | Keeps build outputs (`bin/`, `obj/`), `node_modules/`, `dist/`, `.angular/`, logs, and `task.pdf` out of Git. |
| `README.md` | Full setup, versions, commands, test logins, design decisions, assumptions, and incomplete items. |
| `EXPLAIN.md` | This plain-English guide. |
