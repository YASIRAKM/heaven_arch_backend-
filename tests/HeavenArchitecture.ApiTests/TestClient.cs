using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace HeavenArchitecture.ApiTests;

/// <summary>Helpers over HttpClient for the { data, meta } / { error } envelopes.</summary>
public static class TestClient
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static int _counter;

    public sealed record Session(HttpClient Client, string Email, string Password, Guid BusinessId, Guid UserId);

    public static async Task<Session> RegisterAsync(this ApiFactory factory, string businessName = "Test Co")
    {
        var client = factory.CreateClient();
        var n = Interlocked.Increment(ref _counter);
        var email = $"owner{n}-{Guid.NewGuid():N}@test.local";
        var resp = await client.PostJsonAsync("/api/v1/auth/register", new { businessName, fullName = "Owner " + n, email, password = "Passw0rd!123", currency = "INR" });
        resp.EnsureSuccessStatusCode();
        var data = (await resp.DataAsync())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", data["accessToken"]!.GetValue<string>());
        return new Session(client, email, "Passw0rd!123", Guid.Parse(data["user"]!["businessId"]!.GetValue<string>()), Guid.Parse(data["user"]!["id"]!.GetValue<string>()));
    }

    /// <summary>Adds a member with the given role and returns a client logged in as that member.</summary>
    public static async Task<(HttpClient Client, Guid UserId)> AddMemberAsync(this ApiFactory factory, HttpClient owner, string role)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        var add = await owner.PostJsonAsync("/api/v1/business/members", new { email, fullName = role + " user", password = "Member@12345", role });
        add.EnsureSuccessStatusCode();
        var userId = Guid.Parse((await add.DataAsync())!["userId"]!.GetValue<string>());
        var c = factory.CreateClient();
        var login = await c.PostJsonAsync("/api/v1/auth/login", new { email, password = "Member@12345" });
        login.EnsureSuccessStatusCode();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.DataAsync())!["accessToken"]!.GetValue<string>());
        return (c, userId);
    }

    public static async Task<JsonNode?> DataAsync(this HttpResponseMessage resp)
    {
        var text = await resp.Content.ReadAsStringAsync();
        return string.IsNullOrEmpty(text) ? null : JsonNode.Parse(text)?["data"];
    }

    public static async Task<JsonNode> JsonAsync(this HttpResponseMessage resp) => JsonNode.Parse(await resp.Content.ReadAsStringAsync())!;

    public static async Task<string> ErrorCodeAsync(this HttpResponseMessage resp) => (await resp.JsonAsync())["error"]!["code"]!.GetValue<string>();

    public static async Task<JsonNode> OkDataAsync(this Task<HttpResponseMessage> call)
    {
        var resp = await call;
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"{(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
        return (await resp.DataAsync())!;
    }

    public static Task<HttpResponseMessage> PostJsonAsync(this HttpClient c, string url, object body, string? idempotencyKey = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json) };
        if (idempotencyKey is not null) req.Headers.Add("Idempotency-Key", idempotencyKey);
        return c.SendAsync(req);
    }

    public static Task<HttpResponseMessage> PutJsonAsync(this HttpClient c, string url, object body) => c.PutAsJsonAsync(url, body, Json);

    public static Guid Id(this JsonNode node) => Guid.Parse(node["id"]!.GetValue<string>());

    public static decimal Dec(this JsonNode node, string name) => node[name]!.GetValue<decimal>();

    public static string Str(this JsonNode node, string name) => node[name]!.GetValue<string>();

    // ---------- fixtures ----------

    public static async Task<(Guid ClientId, Guid ProjectId)> CreateProjectAsync(this HttpClient c, string name = "Villa - Whitefield")
    {
        var client = await c.PostJsonAsync("/api/v1/clients", new { name = "Mr. Sharma", place = "Bengaluru", phone = "9880011223" }).OkDataAsync();
        var project = await c.PostJsonAsync($"/api/v1/clients/{client.Id()}/projects", new
        {
            name,
            category = "NewBuilding",
            siteAddress = "Plot 42, Whitefield",
            place = "Whitefield",
            groundFloorSqft = 1250.5m,
            firstFloorSqft = 980.25m,
            status = "Active",
            startDate = "2026-10-01"
        }).OkDataAsync();
        return (client.Id(), project.Id());
    }

    public static async Task<Guid> ApprovedQuotationAsync(this HttpClient c, Guid projectId)
    {
        var q = await c.PostJsonAsync($"/api/v1/projects/{projectId}/quotations",
            new { kind = "Initial", title = "G+1 residence", quotationDate = "2026-10-02", useDefaultTemplate = true }).OkDataAsync();
        await c.PostJsonAsync($"/api/v1/quotations/{q.Id()}/submit", new { }).OkDataAsync();
        await c.PostJsonAsync($"/api/v1/quotations/{q.Id()}/approve", new { }).OkDataAsync();
        return q.Id();
    }

    public static async Task<Guid> VendorAsync(this HttpClient c, string name = "Sri Ganesh Traders", decimal opening = 0)
        => (await c.PostJsonAsync("/api/v1/vendors", new { name, category = "Cement", phone = "9845012345", openingBalance = opening }).OkDataAsync()).Id();

    public static async Task<Guid> DefaultAccountAsync(this HttpClient c)
    {
        var accounts = (await c.GetAsync("/api/v1/cash-accounts").Result.DataAsync())!.AsArray();
        return Guid.Parse(accounts.First(a => a!["isDefault"]!.GetValue<bool>())!["id"]!.GetValue<string>());
    }
}
