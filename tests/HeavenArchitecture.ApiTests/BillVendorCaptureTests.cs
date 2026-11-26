using System.Net;
using System.Net.Http.Headers;

namespace HeavenArchitecture.ApiTests;

[Collection("api")]
public class BillVendorCaptureTests
{
    private readonly ApiFactory _factory;

    public BillVendorCaptureTests(ApiFactory factory) => _factory = factory;

    private static object WiringBill(Guid vendorId, Guid projectId, string number = "W-1001") => new
    {
        projectId,
        vendorId,
        billNumber = number,
        billDate = "2026-10-10",
        category = "Electrical",
        freight = 0m, loading = 0m, otherCharges = 0m, otherAdjustment = 0m, rounding = -0.50m,
        lines = new object[]
        {
            new { itemName = "2.5 sq mm wire", quantity = 2m, unit = "ROL", rate = 2450m, isReturn = false, sortOrder = 1 },
            new { itemName = "PVC tape", quantity = 10m, unit = "NOS", rate = 49.85m, isReturn = false, sortOrder = 2 },
            new { itemName = "Sample switch", quantity = 1m, unit = "NOS", rate = 0m, isReturn = false, sortOrder = 3 }
        }
    };

    [DbFact]
    public async Task Bill_review_post_return_payment_and_void_keep_ledgers_separate()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        var vendorId = await s.Client.VendorAsync(opening: 5_000m);

        var bill = await s.Client.PostJsonAsync("/api/v1/material-bills", WiringBill(vendorId, projectId)).OkDataAsync();
        bill.Dec("grossAmount").Should().Be(5_398.50m);
        bill.Dec("netAmount").Should().Be(5_398.00m);
        bill.Str("status").Should().Be("Draft");
        (await s.Client.PostJsonAsync("/api/v1/material-bills", WiringBill(vendorId, projectId))).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/review", new { }).OkDataAsync();
        var wrong = await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/post", new { confirmedNetAmount = 5_398.50m });
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await wrong.JsonAsync())["error"]!["fields"]!["confirmedNetAmount"].Should().NotBeNull();

        var key = "post-" + Guid.NewGuid();
        await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/post", new { confirmedNetAmount = 5_398.00m }, key).OkDataAsync();
        (await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/post", new { confirmedNetAmount = 5_398.00m }, key)).Headers.Contains("Idempotent-Replayed").Should().BeTrue();
        await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/post", new { confirmedNetAmount = 5_398.00m }).OkDataAsync(); // idempotent without key too

        await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/returns", new
        {
            returnDate = "2026-10-12", reason = "Excess tape",
            lines = new[] { new { itemName = "PVC tape", quantity = 2m, unit = "NOS", rate = 49.85m } }
        }).OkDataAsync();

        var vendorLedger = await s.Client.GetAsync($"/api/v1/vendors/{vendorId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        vendorLedger!.Dec("closingPayable").Should().Be(5_000m + 5_398m - 99.70m);

        var projectLedger = await s.Client.GetAsync($"/api/v1/projects/{projectId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        projectLedger!.Dec("debits").Should().Be(5_398m);
        projectLedger.Dec("credits").Should().Be(99.70m);

        await s.Client.PostJsonAsync($"/api/v1/vendors/{vendorId}/payments", new { paymentDate = "2026-10-15", amount = 4_000m, mode = "Upi", reference = "UPI-9" }, "pay-" + Guid.NewGuid()).OkDataAsync();
        (await s.Client.GetAsync($"/api/v1/vendors/{vendorId}").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.Dec("remainingPayable").Should().Be(6_298.30m);

        var cash = await s.Client.GetAsync("/api/v1/cashbook?from=2026-10-01&to=2026-10-31").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        cash!.Dec("outflows").Should().Be(4_000m);

        await s.Client.PostJsonAsync($"/api/v1/material-bills/{bill.Id()}/void", new { reason = "Wrong vendor" }).OkDataAsync();
        (await s.Client.GetAsync($"/api/v1/projects/{projectId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.Dec("closing").Should().Be(0m);
        (await s.Client.GetAsync($"/api/v1/vendors/{vendorId}").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.Dec("remainingPayable").Should().Be(1_000m);
    }

    [DbFact]
    public async Task Image_capture_needs_review_then_confirm_posts_the_bill()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        var vendorId = await s.Client.VendorAsync();

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(ProjectQuotationTests.PngBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "files", "bill.png");
        form.Add(new StringContent("MaterialBill"), "target");
        form.Add(new StringContent(projectId.ToString()), "projectId");
        var cap = await s.Client.PostAsync("/api/v1/captures/images", form).ContinueWith(t => t.Result.DataAsync()).Unwrap();
        cap!.Str("state").Should().Be("NeedsReview");
        cap["attachments"]!.AsArray().Should().HaveCount(1);
        (await s.Client.GetAsync("/api/v1/material-bills").ContinueWith(t => t.Result.JsonAsync()).Unwrap())["meta"]!["totalCount"]!.GetValue<int>().Should().Be(0);

        (await s.Client.PostJsonAsync($"/api/v1/captures/{cap.Id()}/confirm", new { confirmedNetAmount = 1m })).StatusCode.Should().Be(HttpStatusCode.Conflict); // not reviewed

        var reviewed = await s.Client.PutJsonAsync($"/api/v1/captures/{cap.Id()}/review", new
        {
            fields = new
            {
                vendorId, projectId, billNumber = "C-77", date = "2026-10-11", category = "Cement",
                freight = 0m, loading = 115.01m, otherCharges = 0m, otherAdjustment = 0m, rounding = 0m,
                lines = new[] { new { itemName = "OPC 53", quantity = 1m, unit = "NOS", rate = 24_923.68m, isReturn = false } }
            }
        }).ContinueWith(t => t.Result.DataAsync()).Unwrap();
        reviewed!.Dec("reviewedNetAmount").Should().Be(25_038.69m);

        var confirmed = await s.Client.PostJsonAsync($"/api/v1/captures/{cap.Id()}/confirm", new { confirmedNetAmount = 25_038.69m }).OkDataAsync();
        confirmed.Str("state").Should().Be("Confirmed");
        var bill = await s.Client.GetAsync($"/api/v1/material-bills/{confirmed.Str("resultMaterialBillId")}").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        bill!.Str("status").Should().Be("Posted");
        bill.Str("captureMode").Should().Be("Image");
        bill["attachments"]!.AsArray().Should().HaveCount(1);
    }

    [DbFact]
    public async Task Voice_capture_parses_transcript_and_confirms_an_expense()
    {
        var s = await _factory.RegisterAsync();
        using var form = new MultipartFormDataContent
        {
            { new StringContent("Paid four thousand five hundred for diesel for the generator today"), "transcript" },
            { new StringContent("Expense"), "target" }
        };
        var cap = await s.Client.PostAsync("/api/v1/captures/voice", form).ContinueWith(t => t.Result.DataAsync()).Unwrap();
        cap!.Str("state").Should().Be("NeedsReview");
        cap["original"]!.Dec("amount").Should().Be(4500m);
        cap["original"]!.Str("category").Should().Be("Fuel");

        await s.Client.PutJsonAsync($"/api/v1/captures/{cap.Id()}/review", new
        {
            fields = new { expenseKind = "Overhead", expenseName = "Generator diesel", category = "Fuel", amount = 4500m, date = "2026-10-20",
                freight = 0m, loading = 0m, otherCharges = 0m, otherAdjustment = 0m, rounding = 0m, lines = Array.Empty<object>() }
        }).ContinueWith(t => t.Result.DataAsync()).Unwrap();
        var confirmed = await s.Client.PostJsonAsync($"/api/v1/captures/{cap.Id()}/confirm", new { }).OkDataAsync();
        var expense = await s.Client.GetAsync($"/api/v1/assets-and-expenses/{confirmed.Str("resultExpenseId")}").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        expense!.Dec("amount").Should().Be(4500m);
        expense.Str("sourceMode").Should().Be("Voice");
        expense["projectId"].Should().BeNull(); // overhead is never forced into a project
    }
}
