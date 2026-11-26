using System.Net;
using System.Net.Http.Headers;

namespace HeavenArchitecture.ApiTests;

[Collection("api")]
public class ProjectQuotationTests
{
    private readonly ApiFactory _factory;

    public ProjectQuotationTests(ApiFactory factory) => _factory = factory;

    [DbFact]
    public async Task Project_area_is_calculated_and_client_with_projects_is_archived_not_deleted()
    {
        var s = await _factory.RegisterAsync();
        var (clientId, projectId) = await s.Client.CreateProjectAsync();
        var p = await s.Client.GetAsync($"/api/v1/projects/{projectId}").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        p!["project"]!.Dec("totalSqft").Should().Be(2230.75m);
        p["project"]!["totalSqftOverridden"]!.GetValue<bool>().Should().BeFalse();

        var del = await s.Client.DeleteAsync($"/api/v1/clients/{clientId}").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        del!["archived"]!.GetValue<bool>().Should().BeTrue();
    }

    [DbFact]
    public async Task Plan_upload_accepts_images_and_pdfs_and_rejects_spoofed_content()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        using var form = new MultipartFormDataContent();
        form.Add(File(PngBytes, "image/png"), "files", "ground-floor.png");
        form.Add(File(MinimalPdf, "application/pdf"), "files", "first-floor.pdf");
        form.Add(new StringContent("GroundFloor"), "type");
        var resp = await s.Client.PostAsync($"/api/v1/projects/{projectId}/attachments", form);
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var items = (await resp.DataAsync())!.AsArray();
        items.Should().HaveCount(2);
        items.Single(i => i!["file"]!.Str("contentType") == "application/pdf")!["file"]!["pageCount"]!.GetValue<int>().Should().Be(1);

        var download = await _factory.CreateClient().GetAsync(items[0]!["file"]!.Str("url"));
        download.StatusCode.Should().Be(HttpStatusCode.OK);

        using var bad = new MultipartFormDataContent();
        bad.Add(File(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, "image/png"), "files", "fake.png");
        var badResp = await s.Client.PostAsync($"/api/v1/projects/{projectId}/attachments", bad);
        badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await badResp.ErrorCodeAsync()).Should().Be("FILE_UPLOAD_FAILED");
    }

    [DbFact]
    public async Task Template_quotation_approval_is_idempotent_and_posts_one_credit()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();

        var templates = (await s.Client.GetAsync("/api/v1/quotation-templates").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.AsArray();
        templates[0]!.Dec("grandTotal").Should().Be(656_200m);

        var q = await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/quotations", new { kind = "Initial", title = "G+1", quotationDate = "2026-10-02", useDefaultTemplate = true }).OkDataAsync();
        q.Str("quotationNumber").Should().MatchRegex(@"^QT-\d{4}-0001$");
        q.Dec("totalLabor").Should().Be(212_700m);
        q.Dec("totalMaterialsAndDesign").Should().Be(443_500m);
        q.Dec("designFees").Should().Be(28_500m);
        q.Dec("grandTotal").Should().Be(656_200m);

        (await s.Client.PostJsonAsync($"/api/v1/quotations/{q.Id()}/approve", new { })).StatusCode.Should().Be(HttpStatusCode.Conflict); // not submitted
        await s.Client.PostJsonAsync($"/api/v1/quotations/{q.Id()}/submit", new { }).OkDataAsync();
        (await s.Client.PutJsonAsync($"/api/v1/quotations/{q.Id()}", new { kind = "Initial", title = "x", quotationDate = "2026-10-02", useDefaultTemplate = true }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        var key = "approve-" + Guid.NewGuid();
        await s.Client.PostJsonAsync($"/api/v1/quotations/{q.Id()}/approve", new { }, key).OkDataAsync();
        var replay = await s.Client.PostJsonAsync($"/api/v1/quotations/{q.Id()}/approve", new { }, key);
        replay.Headers.Contains("Idempotent-Replayed").Should().BeTrue();
        await s.Client.PostJsonAsync($"/api/v1/quotations/{q.Id()}/approve", new { }).OkDataAsync();

        var ledger = await s.Client.GetAsync($"/api/v1/projects/{projectId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        ledger!["entries"]!.AsArray().Should().HaveCount(1);
        ledger.Dec("credits").Should().Be(656_200m);
        ledger.Dec("closing").Should().Be(656_200m);
    }

    [DbFact]
    public async Task Approved_revision_supersedes_and_keeps_the_ledger_at_the_amount_in_force()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        var v1 = await s.Client.ApprovedQuotationAsync(projectId);

        var v2 = await s.Client.PostJsonAsync($"/api/v1/quotations/{v1}/revise", new { }).OkDataAsync();
        v2["version"]!.GetValue<int>().Should().Be(2);
        v2.Str("status").Should().Be("Draft");
        await s.Client.PutJsonAsync($"/api/v1/quotations/{v2.Id()}", new
        {
            kind = "Initial", title = "G+1 revised", quotationDate = "2026-10-12", useDefaultTemplate = false,
            phases = new[]
            {
                new { name = "RCC Belt", kind = "Construction", sortOrder = 1, lines = new[] { new { itemNo = "1.1", description = "Belt concrete", laborAmount = 22000m, materialAmount = 41000m, sortOrder = 1 } } },
                new { name = "Design / Permissions", kind = "DesignPermission", sortOrder = 2, lines = new[] { new { itemNo = "2.1", description = "2D Plan", laborAmount = 0m, materialAmount = 3000m, sortOrder = 1 } } }
            }
        }).OkDataAsync();
        await s.Client.PostJsonAsync($"/api/v1/quotations/{v2.Id()}/submit", new { }).OkDataAsync();
        var approved = await s.Client.PostJsonAsync($"/api/v1/quotations/{v2.Id()}/approve", new { }).OkDataAsync();
        approved.Dec("grandTotal").Should().Be(66_000m);

        (await s.Client.GetAsync($"/api/v1/quotations/{v1}").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.Str("status").Should().Be("Superseded");
        var ledger = await s.Client.GetAsync($"/api/v1/projects/{projectId}/ledger").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        ledger!.Dec("closing").Should().Be(66_000m);
        ledger["entries"]!.AsArray().Should().HaveCount(3); // v1 credit, v1 reversal, v2 credit
    }

    [DbFact]
    public async Task Client_advance_credits_project_and_cashbook_separately()
    {
        var s = await _factory.RegisterAsync();
        var (_, projectId) = await s.Client.CreateProjectAsync();
        await s.Client.ApprovedQuotationAsync(projectId);
        await s.Client.PostJsonAsync($"/api/v1/projects/{projectId}/advances", new { receivedDate = "2026-10-05", amount = 200_000m, mode = "Bank", reference = "NEFT-1" }, "adv-" + Guid.NewGuid()).OkDataAsync();

        var detail = await s.Client.GetAsync($"/api/v1/projects/{projectId}").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        detail!["balance"]!.Dec("advancesReceived").Should().Be(200_000m);
        detail["balance"]!.Dec("approvedContractValue").Should().Be(656_200m);
        detail["balance"]!.Dec("balance").Should().Be(856_200m);

        var cash = await s.Client.GetAsync("/api/v1/cashbook?from=2026-10-01&to=2026-10-31").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        cash!.Dec("inflows").Should().Be(200_000m);
        cash.Dec("closing").Should().Be(200_000m);
    }

    private static ByteArrayContent File(byte[] bytes, string type)
    {
        var c = new ByteArrayContent(bytes);
        c.Headers.ContentType = new MediaTypeHeaderValue(type);
        return c;
    }

    internal static readonly byte[] PngBytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    internal static readonly byte[] MinimalPdf = System.Text.Encoding.ASCII.GetBytes(
        "%PDF-1.4\n1 0 obj<</Type /Catalog /Pages 2 0 R>>endobj\n2 0 obj<</Type /Pages /Kids [3 0 R] /Count 1>>endobj\n3 0 obj<</Type /Page /Parent 2 0 R /MediaBox [0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF");
}
