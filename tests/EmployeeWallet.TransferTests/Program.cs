using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

// Console stress tests for Employee Wallet.
// Starts two API instances (ports 5026 and 5027) if they are not already running,
// runs 4 concurrency scenarios (20 parallel requests each, spread across both instances),
// verifies results against BOTH the HTTP APIs and direct SQL queries, and prints PASS/FAIL.

const string DefaultUrl1 = "http://localhost:5026";
const string DefaultUrl2 = "http://localhost:5027";
const string ConnectionString = "Server=.\\SQLEXPRESS;Database=EmployeeWalletDb;Trusted_Connection=True;TrustServerCertificate=True;";
const int ParallelCount = 20;

Console.WriteLine("==================================================================");
Console.WriteLine(" Employee Wallet - Parallel Transfer Tests (2 API instances)");
Console.WriteLine("==================================================================");

ThreadPool.SetMinThreads(64, 64);

var repoRoot = FindRepoRoot();
var apiProjectDir = Path.Combine(repoRoot, "backend", "EmployeeWallet.Api");
var apiProjectFile = Path.Combine(apiProjectDir, "EmployeeWallet.Api.csproj");
var apiDll = Path.Combine(apiProjectDir, "bin", "Debug", "net10.0", "EmployeeWallet.Api.dll");

var url1 = args.Length > 0 ? args[0].TrimEnd('/') : DefaultUrl1;
var url2 = args.Length > 1 ? args[1].TrimEnd('/') : DefaultUrl2;

Console.WriteLine($"Repository root : {repoRoot}");
Console.WriteLine($"API instance 1  : {url1}");
Console.WriteLine($"API instance 2  : {url2}");
Console.WriteLine($"Parallel requests per scenario: {ParallelCount}");
Console.WriteLine();

// 1. Build the API so we always run the current code.
Console.WriteLine("Building API project...");
var buildExit = await RunBuildAsync(apiProjectFile);
if (buildExit != 0 || !File.Exists(apiDll))
{
    Console.WriteLine("FAIL: Could not build EmployeeWallet.Api.");
    return 1;
}

// 2. Start (or reuse) the two API instances.
var startedProcesses = new List<Process>();
using var http1 = new HttpClient { BaseAddress = new Uri(url1), Timeout = TimeSpan.FromSeconds(45) };
using var http2 = new HttpClient { BaseAddress = new Uri(url2), Timeout = TimeSpan.FromSeconds(45) };

var results = new List<(string Name, bool Passed)>();

try
{
    Console.WriteLine("Starting / checking API instance 1...");
    var p1 = await EnsureInstanceRunningAsync(http1, url1, apiDll, apiProjectDir, "api-instance-1.log", startedProcesses);
    Console.WriteLine(p1 != null ? "API instance 1 started by test runner." : "API instance 1 already running (reusing).");

    Console.WriteLine("Starting / checking API instance 2...");
    var p2 = await EnsureInstanceRunningAsync(http2, url2, apiDll, apiProjectDir, "api-instance-2.log", startedProcesses);
    Console.WriteLine(p2 != null ? "API instance 2 started by test runner." : "API instance 2 already running (reusing).");

    // Confirm database is reachable (instance startup applies EF migrations).
    await ExecuteSqlAsync("SELECT 1");

    // Look up user IDs from database seed.
    var aliceId = await GetUserIdAsync("alice");
    var bobId = await GetUserIdAsync("bob");
    var charlieId = await GetUserIdAsync("charlie");
    var dianaId = await GetUserIdAsync("diana");

    // Login via the API instances.
    await LoginAsync(http1, "admin", "Admin@123");
    var aliceToken = await LoginAsync(http1, "alice", "Employee@123");
    var bobToken = await LoginAsync(http2, "bob", "Employee@123");
    var charlieToken = await LoginAsync(http1, "charlie", "Employee@123");

    Console.WriteLine("Logged in admin, alice, bob, charlie via the API instances.");
    Console.WriteLine();

    // ---------------------------------------------------------------
    // Scenario 1: No overspend (20 parallel requests, balance = 4,000)
    // ---------------------------------------------------------------
    await ResetStateAsync();
    await SetBalanceAsync(charlieId, 4000.00m);
    await SetBalanceAsync(dianaId, 10000.00m);

    var s1CharlieBefore = await GetDbBalanceAsync(charlieId);
    var s1DianaBefore = await GetDbBalanceAsync(dianaId);

    var s1Responses = await RunParallelAsync(i =>
    {
        var client = i % 2 == 0 ? http1 : http2;
        var requestId = $"overspend-{Guid.NewGuid():N}-{i}";
        return PostTransferAsync(client, charlieToken, "diana", 500.00m, requestId);
    });

    var s1Succeeded = s1Responses.Count(r => r.StatusCode == 200);
    var s1Rejected400 = s1Responses.Count(r => r.StatusCode == 400);
    var s1CharlieAfterDb = await GetDbBalanceAsync(charlieId);
    var s1DianaAfterDb = await GetDbBalanceAsync(dianaId);
    var s1CharlieApi1 = await GetApiBalanceAsync(http1, charlieToken);
    var s1CharlieApi2 = await GetApiBalanceAsync(http2, charlieToken);
    var s1DianaApi1 = await GetApiBalanceAsync(http1, (await LoginAsync(http2, "diana", "Employee@123")));
    var s1DbCount = await GetSenderTransactionCountAsync(charlieId);
    var s1DbSum = await GetSenderTransactionSumAsync(charlieId);

    var s1Pass =
        s1Succeeded == 8 &&
        s1Rejected400 == 12 &&
        s1CharlieAfterDb == 0.00m &&
        s1DianaAfterDb == 14000.00m &&
        s1CharlieApi1 == s1CharlieAfterDb && s1CharlieApi2 == s1CharlieAfterDb &&
        s1DianaApi1 == s1DianaAfterDb &&
        s1DbCount == s1Succeeded &&
        s1DbSum == (s1CharlieBefore - s1CharlieAfterDb) &&
        (s1CharlieAfterDb + s1DianaAfterDb == s1CharlieBefore + s1DianaBefore);

    PrintScenario(
        "1. No overspend (20 x Rs.500 from Charlie, starting balance Rs.4,000)",
        s1Pass,
        new[]
        {
            $"HTTP 200 succeeded: {s1Succeeded} (expected 8), HTTP 400 rejected: {s1Rejected400} (expected 12)",
            $"Charlie final balance: Rs. {s1CharlieAfterDb:F2} (before Rs. {s1CharlieBefore:F2}) [API1={s1CharlieApi1:F2}, API2={s1CharlieApi2:F2}, DB={s1CharlieAfterDb:F2}]",
            $"Diana final balance  : Rs. {s1DianaAfterDb:F2} (before Rs. {s1DianaBefore:F2}) [API={s1DianaApi1:F2}, DB={s1DianaAfterDb:F2}]",
            $"DB committed transfers: count={s1DbCount}, sum=Rs. {s1DbSum:F2}; balance never < 0: {s1CharlieAfterDb >= 0}"
        });
    results.Add(("No overspend", s1Pass));

    // ---------------------------------------------------------------
    // Scenario 2: Daily limit holds (20 parallel x Rs.1,000, limit 10,000)
    // ---------------------------------------------------------------
    await ResetStateAsync();
    await SetBalanceAsync(charlieId, 50000.00m);
    await SetBalanceAsync(dianaId, 10000.00m);

    var s2CharlieBefore = await GetDbBalanceAsync(charlieId);
    var s2DianaBefore = await GetDbBalanceAsync(dianaId);

    var s2Responses = await RunParallelAsync(i =>
    {
        var client = i % 2 == 0 ? http1 : http2;
        var requestId = $"dailylimit-{Guid.NewGuid():N}-{i}";
        return PostTransferAsync(client, charlieToken, "diana", 1000.00m, requestId);
    });

    var s2Succeeded = s2Responses.Count(r => r.StatusCode == 200);
    var s2Rejected400 = s2Responses.Count(r => r.StatusCode == 400);
    var s2RejectedLimit = s2Responses.Count(r => r.StatusCode == 400 && r.Body.Contains("DAILY_LIMIT_EXCEEDED"));
    var s2CharlieAfterDb = await GetDbBalanceAsync(charlieId);
    var s2DianaAfterDb = await GetDbBalanceAsync(dianaId);
    var s2CharlieApi1 = await GetApiBalanceAsync(http1, charlieToken);
    var s2CharlieApi2 = await GetApiBalanceAsync(http2, charlieToken);
    var s2DbCount = await GetSenderTransactionCountAsync(charlieId);
    var s2DbSum = await GetSenderTransactionSumAsync(charlieId);
    var s2TodayIstSum = await GetTodayIstTransferSumAsync(charlieId);

    var s2Pass =
        s2Succeeded == 10 &&
        s2Rejected400 == 10 &&
        s2RejectedLimit == 10 &&
        s2CharlieAfterDb == 40000.00m &&
        s2DianaAfterDb == 20000.00m &&
        s2CharlieApi1 == s2CharlieAfterDb && s2CharlieApi2 == s2CharlieAfterDb &&
        s2DbCount == 10 &&
        s2DbSum == 10000.00m &&
        s2TodayIstSum <= 10000.00m &&
        (s2CharlieAfterDb + s2DianaAfterDb == s2CharlieBefore + s2DianaBefore);

    PrintScenario(
        "2. Daily limit holds (20 x Rs.1,000 from Charlie, limit Rs.10,000 IST day, balance Rs.50,000)",
        s2Pass,
        new[]
        {
            $"HTTP 200 succeeded: {s2Succeeded} (expected 10), HTTP 400 DAILY_LIMIT_EXCEEDED: {s2RejectedLimit} (expected 10)",
            $"Charlie final balance: Rs. {s2CharlieAfterDb:F2} (before Rs. {s2CharlieBefore:F2}) [API1={s2CharlieApi1:F2}, API2={s2CharlieApi2:F2}, DB={s2CharlieAfterDb:F2}]",
            $"Diana final balance  : Rs. {s2DianaAfterDb:F2} (before Rs. {s2DianaBefore:F2}) [DB={s2DianaAfterDb:F2}]",
            $"Sum transferred today (IST): Rs. {s2TodayIstSum:F2} (limit Rs. 10,000.00); DB rows={s2DbCount}"
        });
    results.Add(("Daily limit holds", s2Pass));

    // ---------------------------------------------------------------
    // Scenario 3: Same request ID transfers only once (20 identical parallel)
    // ---------------------------------------------------------------
    await ResetStateAsync();
    await SetBalanceAsync(aliceId, 10000.00m);
    await SetBalanceAsync(bobId, 10000.00m);

    var s3AliceBefore = await GetDbBalanceAsync(aliceId);
    var s3BobBefore = await GetDbBalanceAsync(bobId);
    var sharedRequestId = $"idem-{Guid.NewGuid():N}";

    var s3Responses = await RunParallelAsync(i =>
    {
        var client = i % 2 == 0 ? http1 : http2;
        return PostTransferAsync(client, aliceToken, "bob", 100.00m, sharedRequestId);
    });

    var s3All200 = s3Responses.All(r => r.StatusCode == 200);
    var distinctTxIds = s3Responses.Select(r => r.TransactionId).Distinct().ToList();
    var s3NonDuplicate = s3Responses.Count(r => r.IsDuplicate == false);
    var s3DuplicateFlags = s3Responses.Count(r => r.IsDuplicate == true);
    var s3AliceAfterDb = await GetDbBalanceAsync(aliceId);
    var s3BobAfterDb = await GetDbBalanceAsync(bobId);
    var s3AliceApi1 = await GetApiBalanceAsync(http1, aliceToken);
    var s3AliceApi2 = await GetApiBalanceAsync(http2, aliceToken);
    var s3RowsWithReqId = await GetTransactionCountByRequestIdAsync(aliceId, sharedRequestId);

    // Same RequestId with different payload must return 409 and not move money.
    var s3Conflict = await PostTransferAsync(http1, aliceToken, "bob", 200.00m, sharedRequestId);
    var s3ConflictHttp2 = await PostTransferAsync(http2, aliceToken, "bob", 200.00m, sharedRequestId);
    var s3AliceAfterConflictDb = await GetDbBalanceAsync(aliceId);

    var s3Pass =
        s3All200 &&
        distinctTxIds.Count == 1 && distinctTxIds[0] != null &&
        s3NonDuplicate == 1 && s3DuplicateFlags == 19 &&
        s3AliceAfterDb == 9900.00m && s3BobAfterDb == 10100.00m &&
        s3AliceApi1 == s3AliceAfterDb && s3AliceApi2 == s3AliceAfterDb &&
        s3RowsWithReqId == 1 &&
        s3Conflict.StatusCode == 409 && s3ConflictHttp2.StatusCode == 409 &&
        s3AliceAfterConflictDb == s3AliceAfterDb;

    PrintScenario(
        "3. Same request ID transfers once (20 parallel identical requests + 409 conflict check)",
        s3Pass,
        new[]
        {
            $"HTTP 200 responses: {s3Responses.Count(r => r.StatusCode == 200)}/20; distinct transactionIds: {distinctTxIds.Count} (id={string.Join(",", distinctTxIds)})",
            $"isDuplicate=false count: {s3NonDuplicate} (expected 1), isDuplicate=true count: {s3DuplicateFlags} (expected 19)",
            $"Alice final balance: Rs. {s3AliceAfterDb:F2} (before Rs. {s3AliceBefore:F2}) [API1={s3AliceApi1:F2}, API2={s3AliceApi2:F2}, DB={s3AliceAfterDb:F2}]",
            $"Bob final balance  : Rs. {s3BobAfterDb:F2} (before Rs. {s3BobBefore:F2}) [DB={s3BobAfterDb:F2}]",
            $"DB rows with RequestId: {s3RowsWithReqId} (expected 1); same RequestId + diff amount status: API1={s3Conflict.StatusCode}, API2={s3ConflictHttp2.StatusCode} (expected 409), balance still Rs. {s3AliceAfterConflictDb:F2}"
        });
    results.Add(("Same request ID transfers once", s3Pass));

    // ---------------------------------------------------------------
    // Scenario 4: A <-> B simultaneous transfers (no deadlocks)
    // ---------------------------------------------------------------
    await ResetStateAsync();
    await SetBalanceAsync(aliceId, 10000.00m);
    await SetBalanceAsync(bobId, 10000.00m);

    var sw = Stopwatch.StartNew();
    var s4Responses = await RunParallelAsync(i =>
    {
        // Even split: 5 of (A->B on inst1), 5 of (A->B on inst2), 5 of (B->A on inst1), 5 of (B->A on inst2).
        var client = i % 2 == 0 ? http1 : http2;
        return (i % 4) < 2
            ? PostTransferAsync(client, aliceToken, "bob", 500.00m, $"a2b-{Guid.NewGuid():N}-{i}")
            : PostTransferAsync(client, bobToken, "alice", 500.00m, $"b2a-{Guid.NewGuid():N}-{i}");
    });
    sw.Stop();

    var s4Ok200 = s4Responses.Count(r => r.StatusCode == 200);
    var s4Non200 = s4Responses.Count(r => r.StatusCode != 200);
    var s4AliceAfterDb = await GetDbBalanceAsync(aliceId);
    var s4BobAfterDb = await GetDbBalanceAsync(bobId);
    var s4AliceApi1 = await GetApiBalanceAsync(http1, aliceToken);
    var s4BobApi2 = await GetApiBalanceAsync(http2, bobToken);
    var s4DbCount = await GetAllTransactionCountAsync();

    var s4Pass =
        s4Ok200 == 20 &&
        s4Non200 == 0 &&
        s4AliceAfterDb == 10000.00m &&
        s4BobAfterDb == 10000.00m &&
        s4AliceApi1 == s4AliceAfterDb &&
        s4BobApi2 == s4BobAfterDb &&
        s4DbCount == 20 &&
        (s4AliceAfterDb + s4BobAfterDb == 20000.00m);

    PrintScenario(
        "4. A <-> B simultaneous transfers (10 Alice->Bob + 10 Bob->Alice in parallel, no deadlocks)",
        s4Pass,
        new[]
        {
            $"Completed in {sw.ElapsedMilliseconds} ms; HTTP 200: {s4Ok200}/20, non-200 (deadlocks/errors): {s4Non200} (expected 0)",
            $"Alice (A) final balance: Rs. {s4AliceAfterDb:F2} [API={s4AliceApi1:F2}, DB={s4AliceAfterDb:F2}] (sent 5,000, received 5,000)",
            $"Bob (B) final balance  : Rs. {s4BobAfterDb:F2} [API={s4BobApi2:F2}, DB={s4BobAfterDb:F2}] (sent 5,000, received 5,000)",
            $"DB committed transfer rows: {s4DbCount} (expected 20); total money conserved: {s4AliceAfterDb + s4BobAfterDb == 20000.00m}"
        });
    results.Add(("A<->B no deadlocks", s4Pass));

    if (s4Non200 > 0)
    {
        Console.WriteLine("Sample non-200 responses from scenario 4:");
        foreach (var r in s4Responses.Where(r => r.StatusCode != 200).Take(3))
        {
            Console.WriteLine($"  Status={r.StatusCode}, Body={r.Body}");
        }
        Console.WriteLine();
    }

    // Final summary
    Console.WriteLine("==================================================================");
    Console.WriteLine(" FINAL SUMMARY");
    Console.WriteLine("==================================================================");
    foreach (var (name, passed) in results)
    {
        Console.WriteLine($"{(passed ? "PASS" : "FAIL"),-4}  {name}");
    }
    var allPassed = results.All(r => r.Passed);
    Console.WriteLine();
    Console.WriteLine($"OVERALL RESULT: {(allPassed ? "PASS" : "FAIL")} ({results.Count(r => r.Passed)}/{results.Count} scenarios passed)");
    Console.WriteLine($"API instance logs: {Path.Combine(Path.GetTempPath(), "api-instance-1.log")}, {Path.Combine(Path.GetTempPath(), "api-instance-2.log")}");

    // Reset scenario-independent balances back to seed values (10,000) while keeping history clean for demo?
    // Keep final balances exactly as printed so they can be verified in the database immediately.
    return allPassed ? 0 : 1;
}
catch (Exception ex)
{
    Console.WriteLine($"FAIL: Unhandled exception during test run: {ex}");
    return 1;
}
finally
{
    foreach (var proc in startedProcesses)
    {
        try
        {
            if (!proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
                proc.WaitForExit(5000);
            }
        }
        catch
        {
            // ignore cleanup errors
        }
        proc.Dispose();
    }
}

// =====================================================================
// Helper functions
// =====================================================================

string FindRepoRoot()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir != null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "EmployeeWallet.slnx")))
            return dir.FullName;
        dir = dir.Parent!;
    }

    dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "EmployeeWallet.slnx")))
            return dir.FullName;
        dir = dir.Parent!;
    }

    throw new InvalidOperationException("Could not find repository root containing EmployeeWallet.slnx.");
}

async Task<int> RunBuildAsync(string projectFile)
{
    var psi = new ProcessStartInfo("dotnet", $"build \"{projectFile}\" --nologo -v q")
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    using var p = Process.Start(psi)!;
    var outTask = p.StandardOutput.ReadToEndAsync();
    var errTask = p.StandardError.ReadToEndAsync();
    await Task.WhenAll(outTask, errTask, p.WaitForExitAsync());
    if (p.ExitCode != 0)
    {
        Console.WriteLine(outTask.Result);
        Console.WriteLine(errTask.Result);
    }
    return p.ExitCode;
}

async Task<bool> IsApiUpAsync(HttpClient client)
{
    try
    {
        using var resp = await client.GetAsync("/swagger/v1/swagger.json");
        return resp.IsSuccessStatusCode;
    }
    catch
    {
        return false;
    }
}

async Task<Process?> EnsureInstanceRunningAsync(
    HttpClient client,
    string url,
    string dllPath,
    string workingDir,
    string logFileName,
    List<Process> started)
{
    if (await IsApiUpAsync(client))
    {
        return null;
    }

    var logPath = Path.Combine(Path.GetTempPath(), logFileName);
    var logStream = new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);

    var psi = new ProcessStartInfo("dotnet", $"\"{dllPath}\" --urls {url}")
    {
        WorkingDirectory = workingDir,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true
    };
    psi.Environment["ASPNETCORE_URLS"] = url;
    psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";

    var proc = Process.Start(psi)!;
    started.Add(proc);

    _ = Task.Run(async () =>
    {
        try { await proc.StandardOutput.BaseStream.CopyToAsync(logStream); }
        catch { /* process exited */ }
    });
    _ = Task.Run(async () =>
    {
        try { await proc.StandardError.BaseStream.CopyToAsync(logStream); }
        catch { /* process exited */ }
    });

    var deadline = DateTime.UtcNow.AddSeconds(90);
    while (DateTime.UtcNow < deadline)
    {
        if (proc.HasExited)
        {
            throw new InvalidOperationException($"API process on {url} exited with code {proc.ExitCode}. See {logPath}");
        }
        if (await IsApiUpAsync(client))
        {
            return proc;
        }
        await Task.Delay(500);
    }

    throw new TimeoutException($"API on {url} did not become ready within 90 seconds. See {logPath}");
}

async Task<string> LoginAsync(HttpClient client, string username, string password)
{
    using var resp = await client.PostAsync("/api/auth/login", JsonContent(new { username, password }));
    var body = await resp.Content.ReadAsStringAsync();
    if (!resp.IsSuccessStatusCode)
        throw new InvalidOperationException($"Login failed for {username}: {(int)resp.StatusCode} {body}");

    using var doc = JsonDocument.Parse(body);
    return doc.RootElement.GetProperty("token").GetString()!;
}

async Task<ApiResult> PostTransferAsync(HttpClient client, string token, string receiverUsername, decimal amount, string requestId)
{
    try
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/wallet/transfer")
        {
            Content = JsonContent(new { receiverUsername, amount, requestId })
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var resp = await client.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();

        long? txId = null;
        bool? isDup = null;
        if (resp.IsSuccessStatusCode)
        {
            using var doc = JsonDocument.Parse(body);
            txId = doc.RootElement.GetProperty("transactionId").GetInt64();
            isDup = doc.RootElement.GetProperty("isDuplicate").GetBoolean();
        }

        return new ApiResult((int)resp.StatusCode, body, txId, isDup);
    }
    catch (Exception ex)
    {
        return new ApiResult(-1, ex.GetType().Name + ": " + ex.Message, null, null);
    }
}

async Task<decimal> GetApiBalanceAsync(HttpClient client, string token)
{
    using var req = new HttpRequestMessage(HttpMethod.Get, "/api/wallet/balance");
    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    using var resp = await client.SendAsync(req);
    var body = await resp.Content.ReadAsStringAsync();
    if (!resp.IsSuccessStatusCode)
        throw new InvalidOperationException($"Balance API failed: {(int)resp.StatusCode} {body}");
    using var doc = JsonDocument.Parse(body);
    return doc.RootElement.GetProperty("balance").GetDecimal();
}

async Task<List<ApiResult>> RunParallelAsync(Func<int, Task<ApiResult>> action)
{
    using var gate = new ManualResetEventSlim(false);
    var tasks = Enumerable.Range(0, ParallelCount).Select(i =>
        Task.Factory.StartNew(async () =>
        {
            gate.Wait(TimeSpan.FromSeconds(30));
            return await action(i);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap()
    ).ToArray();

    await Task.Delay(300); // let all 20 dedicated threads start and wait on the gate
    gate.Set();
    return (await Task.WhenAll(tasks)).ToList();
}

StringContent JsonContent(object value) =>
    new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

void PrintScenario(string title, bool passed, IEnumerable<string> lines)
{
    Console.WriteLine("------------------------------------------------------------------");
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  |  {title}");
    Console.WriteLine("------------------------------------------------------------------");
    foreach (var line in lines)
        Console.WriteLine("  " + line);
    Console.WriteLine();
}

async Task ExecuteSqlAsync(string sql, params SqlParameter[] parameters)
{
    await using var conn = new SqlConnection(ConnectionString);
    await conn.OpenAsync();
    await using var cmd = new SqlCommand(sql, conn);
    cmd.Parameters.AddRange(parameters);
    await cmd.ExecuteNonQueryAsync();
}

async Task<T> ScalarSqlAsync<T>(string sql, params SqlParameter[] parameters)
{
    await using var conn = new SqlConnection(ConnectionString);
    await conn.OpenAsync();
    await using var cmd = new SqlCommand(sql, conn);
    cmd.Parameters.AddRange(parameters);
    var val = await cmd.ExecuteScalarAsync();
    return (T)Convert.ChangeType(val!, typeof(T));
}

async Task ResetStateAsync()
{
    await ExecuteSqlAsync("DELETE FROM Transactions; UPDATE Wallets SET Balance = 10000.00, Status = 'Active';");
}

Task SetBalanceAsync(int userId, decimal balance) =>
    ExecuteSqlAsync("UPDATE Wallets SET Balance = @b WHERE UserId = @u",
        new SqlParameter("@b", balance), new SqlParameter("@u", userId));

Task<int> GetUserIdAsync(string username) =>
    ScalarSqlAsync<int>("SELECT Id FROM Users WHERE Username = @u", new SqlParameter("@u", username));

Task<decimal> GetDbBalanceAsync(int userId) =>
    ScalarSqlAsync<decimal>("SELECT Balance FROM Wallets WHERE UserId = @u", new SqlParameter("@u", userId));

Task<int> GetSenderTransactionCountAsync(int senderId) =>
    ScalarSqlAsync<int>("SELECT COUNT(*) FROM Transactions WHERE SenderId = @s AND Type = 'Transfer'", new SqlParameter("@s", senderId));

Task<decimal> GetSenderTransactionSumAsync(int senderId) =>
    ScalarSqlAsync<decimal>("SELECT ISNULL(SUM(Amount), 0) FROM Transactions WHERE SenderId = @s AND Type = 'Transfer'", new SqlParameter("@s", senderId));

Task<int> GetTransactionCountByRequestIdAsync(int senderId, string requestId) =>
    ScalarSqlAsync<int>("SELECT COUNT(*) FROM Transactions WHERE SenderId = @s AND RequestId = @r",
        new SqlParameter("@s", senderId), new SqlParameter("@r", requestId));

Task<int> GetAllTransactionCountAsync() =>
    ScalarSqlAsync<int>("SELECT COUNT(*) FROM Transactions WHERE Type = 'Transfer'");

Task<decimal> GetTodayIstTransferSumAsync(int senderId)
{
    var nowIst = DateTime.UtcNow.AddHours(5.5);
    var dayStartUtc = new DateTime(nowIst.Year, nowIst.Month, nowIst.Day, 0, 0, 0, DateTimeKind.Unspecified).AddHours(-5.5);
    return ScalarSqlAsync<decimal>(
        "SELECT ISNULL(SUM(Amount), 0) FROM Transactions WHERE SenderId = @s AND Type = 'Transfer' AND CreatedAtUtc >= @start",
        new SqlParameter("@s", senderId), new SqlParameter("@start", dayStartUtc));
}

record ApiResult(int StatusCode, string Body, long? TransactionId, bool? IsDuplicate);
