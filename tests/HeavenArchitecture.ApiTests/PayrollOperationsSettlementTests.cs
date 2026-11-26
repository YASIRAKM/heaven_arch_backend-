using System.Net;

namespace HeavenArchitecture.ApiTests;

[Collection("api")]
public class PayrollOperationsSettlementTests
{
    private readonly ApiFactory _factory;

    public PayrollOperationsSettlementTests(ApiFactory factory) => _factory = factory;

    [DbFact]
    public async Task Weekly_payroll_snapshot_advance_recovery_cashbook_and_labour_allocation()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        var emp = await s.Client.PostJsonAsync("/api/v1/employees", new
        {
            fullName = "Imran Khan", role = "Mason", joiningDate = "2026-01-10", wageType = "Daily", dailyRate = 900m, monthlySalary = 0m,
            hourlyOtRate = 120m, shiftOtRate = 400m, payeeDetails = "UPI imran@upi", isActive = true
        }).OkDataAsync();

        foreach (var (date, status, hours, shifts) in new[] { ("2026-10-19", "FullDay", 2m, 0m), ("2026-10-20", "FullDay", 0m, 1m), ("2026-10-21", "HalfDay", 0m, 0m), ("2026-10-22", "Absent", 0m, 0m) })
            await s.Client.PostJsonAsync("/api/v1/attendance", new { employeeId = emp.Id(), workDate = date, status, projectId, overtimeHours = hours, overtimeShifts = shifts }).OkDataAsync();
        var dup = await s.Client.PostJsonAsync("/api/v1/attendance", new { employeeId = emp.Id(), workDate = "2026-10-19", status = "FullDay", overtimeHours = 0m, overtimeShifts = 0m });
        dup.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await dup.ErrorCodeAsync()).Should().Be("DUPLICATE_RECORD");

        await s.Client.PostJsonAsync($"/api/v1/employees/{emp.Id()}/advances", new { advanceDate = "2026-10-18", amount = 1000m, reason = "Festival" }).OkDataAsync();

        var key = "gen-" + Guid.NewGuid();
        var run = await s.Client.PostJsonAsync("/api/v1/payroll/weeks/generate", new { weekStart = "2026-10-21" }, key).OkDataAsync();
        run["run"]!.Str("weekStart").Should().Be("2026-10-19");
        var payment = run["payments"]!.AsArray().Single()!;
        payment.Dec("payableUnits").Should().Be(2.5m);
        payment.Dec("regularPay").Should().Be(2250m);
        payment.Dec("otPay").Should().Be(640m);
        payment.Dec("advances").Should().Be(1000m);
        payment.Dec("netPay").Should().Be(1890m);
        (await s.Client.PostJsonAsync("/api/v1/payroll/weeks/generate", new { weekStart = "2026-10-21" }, key)).Headers.Contains("Idempotent-Replayed").Should().BeTrue();
        (await s.Client.PostJsonAsync("/api/v1/payroll/weeks/generate", new { weekStart = "2026-10-19" }).OkDataAsync())["payments"]!.AsArray().Should().HaveCount(1);

        // Wage change after generation does not touch the snapshot.
        await s.Client.PutJsonAsync($"/api/v1/employees/{emp.Id()}", new { fullName = "Imran Khan", joiningDate = "2026-01-10", wageType = "Daily", dailyRate = 1500m, monthlySalary = 0m, hourlyOtRate = 120m, shiftOtRate = 400m, isActive = true });
        var runId = run["run"]!.Id();
        (await s.Client.PostJsonAsync($"/api/v1/payroll/payments/{payment.Id()}/mark-paid", new { mode = "Upi" })).StatusCode.Should().Be(HttpStatusCode.Conflict); // not approved
        await s.Client.PostJsonAsync($"/api/v1/payroll/runs/{runId}/approve", new { }).OkDataAsync();

        var attendanceId = (await s.Client.GetAsync($"/api/v1/attendance?employeeId={emp.Id()}&from=2026-10-19&to=2026-10-19").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.AsArray()[0]!.Id();
        (await s.Client.PutJsonAsync($"/api/v1/attendance/{attendanceId}", new { status = "Absent", overtimeHours = 0m, overtimeShifts = 0m })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var paid = await s.Client.PostJsonAsync($"/api/v1/payroll/payments/{payment.Id()}/mark-paid", new { paidDate = "2026-10-25", mode = "Upi", paymentReference = "UPI-551" }, "paid-" + Guid.NewGuid()).OkDataAsync();
        paid.Str("status").Should().Be("Paid");
        paid.Dec("dailyRate").Should().Be(900m);

        var cash = await s.Client.GetAsync("/api/v1/cashbook?from=2026-10-01&to=2026-10-31").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        cash!.Dec("outflows").Should().Be(1000m + 1890m);
        var ledger = await s.Client.GetAsync($"/api/v1/projects/{projectId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        ledger!.Dec("debits").Should().Be(2890m); // gross labour allocated to the project
        (await s.Client.GetAsync($"/api/v1/payroll/runs/{runId}").ContinueWith(t => t.Result.DataAsync()).Unwrap())!["run"]!.Str("status").Should().Be("Paid");
        (await s.Client.GetAsync($"/api/v1/payroll/runs/{runId}/pdf")).Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
    }

    [DbFact]
    public async Task Vehicle_margin_and_overhead_are_not_forced_into_projects()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        var v = await s.Client.PostJsonAsync("/api/v1/vehicles", new { name = "Tata 407", vehicleType = "Truck", registrationNumber = "ka01ab1234", ownership = "Owned", status = "Active" }).OkDataAsync();
        v.Str("registrationNumber").Should().Be("KA01AB1234");

        await s.Client.PostJsonAsync($"/api/v1/vehicles/{v.Id()}/transactions", new { transactionDate = "2026-10-20", direction = "Income", category = "Income", amount = 12_000m, mode = "Bank" }).OkDataAsync();
        await s.Client.PostJsonAsync($"/api/v1/vehicles/{v.Id()}/transactions", new { transactionDate = "2026-10-20", direction = "Expense", category = "Fuel", amount = 2_500m, projectId, mode = "Cash" }).OkDataAsync();
        var toll = await s.Client.PostJsonAsync($"/api/v1/vehicles/{v.Id()}/transactions", new { transactionDate = "2026-10-21", direction = "Expense", category = "Toll", amount = 300m, mode = "Cash" }).OkDataAsync();
        (await s.Client.PostJsonAsync($"/api/v1/vehicles/{v.Id()}/transactions", new { transactionDate = "2026-10-21", direction = "Income", category = "Fuel", amount = 1m, mode = "Cash" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await s.Client.PutJsonAsync($"/api/v1/vehicles/{v.Id()}/transactions/{toll.Id()}", new { transactionDate = "2026-10-21", direction = "Expense", category = "Toll", amount = 350m, mode = "Cash" });

        var tx = await s.Client.GetAsync($"/api/v1/vehicles/{v.Id()}/transactions?from=2026-10-01&to=2026-10-31").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        tx!.Dec("income").Should().Be(12_000m);
        tx.Dec("expenses").Should().Be(2_850m);
        tx.Dec("margin").Should().Be(9_150m);

        await s.Client.PostJsonAsync("/api/v1/assets-and-expenses", new { kind = "Overhead", name = "Office rent", category = "Rent", entryDate = "2026-10-05", quantity = 1m, amount = 12_000m }).OkDataAsync();
        await s.Client.PostJsonAsync("/api/v1/assets-and-expenses", new { kind = "Asset", name = "Concrete mixer", category = "Equipment", entryDate = "2026-10-06", quantity = 1m, amount = 45_000m, condition = "New" }).OkDataAsync();
        (await s.Client.PostJsonAsync("/api/v1/assets-and-expenses", new { kind = "SiteExpense", name = "Tea", category = "Food", entryDate = "2026-10-06", quantity = 1m, amount = 200m }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var ledger = await s.Client.GetAsync($"/api/v1/projects/{projectId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        ledger!.Dec("debits").Should().Be(2_500m); // only the fuel allocated to the project

        var pl = await s.Client.GetAsync("/api/v1/reports/profit-loss?from=2026-10-01&to=2026-10-31").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        pl!.Dec("totalRevenue").Should().Be(12_000m);
        pl.Dec("totalExpenses").Should().Be(2_850m + 12_000m); // asset purchase is excluded
        pl["excludedFromProfitLoss"]!.AsArray().First()!.Dec("amount").Should().Be(45_000m);
    }

    [DbFact]
    public async Task Settlement_closes_the_project_rejects_postings_and_owner_can_reopen()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        await s.Client.ApprovedQuotationAsync(projectId);
        await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/advances", new { receivedDate = "2026-10-05", amount = 500_000m, mode = "Bank" }).OkDataAsync();

        var preview = await s.Client.GetAsync($"/api/v1/projects/{projectId}/settlement-preview").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        preview!.Dec("contractValue").Should().Be(656_200m);
        preview.Dec("netAmount").Should().Be(156_200m);
        preview.Str("direction").Should().Be("Receivable");

        var draft = await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/settlements", new { settlementDate = "2026-10-31" }).OkDataAsync();
        draft.Str("settlementNumber").Should().MatchRegex(@"^ST-\d{4}-0001$");
        var final = await s.Client.PostJsonAsync($"/api/v1/settlements/{draft.Id()}/finalize", new { }, "fin-" + Guid.NewGuid()).OkDataAsync();
        final.Str("status").Should().Be("Finalized");
        final.Str("certificateUrl").Should().Contain("token=");
        (await s.Client.GetAsync($"/api/v1/settlements/{draft.Id()}/pdf")).Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");

        var blocked = await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/advances", new { receivedDate = "2026-11-01", amount = 1m, mode = "Cash" });
        blocked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await blocked.ErrorCodeAsync()).Should().Be("PROJECT_CLOSED");

        var (admin, _) = await _factory.AddMemberAsync(s.Client, "Administrator");
        (await admin.PostJsonAsync($"/api/v1/projects/{projectId}/reopen", new { reason = "Client asked for extra work" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/reopen", new { reason = "Client asked for extra work" }).OkDataAsync()).Str("status").Should().Be("Active");
        await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/advances", new { receivedDate = "2026-11-01", amount = 1m, mode = "Cash" }).OkDataAsync();

        var audit = await s.Client.GetAsync("/api/v1/audit?action=project.reopened").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        audit!.AsArray().Single()!.Str("reason").Should().Be("Client asked for extra work");
    }

    [DbFact]
    public async Task Exports_in_every_format_and_shares_expire_or_revoke()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        var quotationId = await s.Client.ApprovedQuotationAsync(projectId);

        foreach (var format in new[] { "Xlsx", "Csv", "Pdf" })
        {
            var job = await s.Client.PostJsonAsync("/api/v1/exports", new { reportType = "ProjectStatement", format, projectId, from = "2026-10-01", to = "2026-10-31", includeAttachments = true }).OkDataAsync();
            job.Str("status").Should().Be("Completed");
            var file = await _factory.CreateClient().GetAsync(job.Str("downloadUrl"));
            file.StatusCode.Should().Be(HttpStatusCode.OK);
            var bytes = await file.Content.ReadAsByteArrayAsync();
            if (format == "Xlsx") bytes.Take(2).Should().Equal((byte)'P', (byte)'K');
            if (format == "Pdf") bytes.Take(4).Should().Equal((byte)'%', (byte)'P', (byte)'D', (byte)'F');
            if (format == "Csv") System.Text.Encoding.UTF8.GetString(bytes).Should().Contain("656200.00");
        }

        var quotePdf = await s.Client.PostJsonAsync("/api/v1/exports", new { reportType = "Quotation", format = "Pdf", quotationId }).OkDataAsync();
        var share = await s.Client.PostJsonAsync("/api/v1/shares", new { exportId = quotePdf.Id(), expiresInHours = 2, label = "For client" }).OkDataAsync();
        var anon = _factory.CreateClient();
        (await anon.GetAsync(share.Str("url"))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await s.Client.DeleteAsync($"/api/v1/shares/{share.Id()}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await anon.GetAsync(share.Str("url"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await anon.GetAsync("/api/v1/shared/forged-token")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var dashboard = await s.Client.GetAsync("/api/v1/reports/dashboard?from=2026-10-01&to=2026-10-31").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        dashboard!.Dec("approvedQuotationValue").Should().Be(656_200m);
        dashboard["meta"]!.Str("timeZoneId").Should().Be("Asia/Kolkata");
    }
}
