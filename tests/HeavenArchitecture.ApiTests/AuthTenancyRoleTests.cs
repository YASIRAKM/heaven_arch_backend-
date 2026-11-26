using System.Net;

namespace HeavenArchitecture.ApiTests;

[Collection("api")]
public class AuthTenancyRoleTests
{
    private readonly ApiFactory _factory;

    public AuthTenancyRoleTests(ApiFactory factory) => _factory = factory;

    [DbFact]
    public async Task Register_creates_owner_business_and_default_cash_accounts()
    {
        var s = await _factory.RegisterAsync("Heaven Architecture");
        var me = await s.Client.GetAsync("/api/v1/auth/me").ContinueWith(t => t.Result.DataAsync()).Unwrap();
        me!.Str("role").Should().Be("Owner");
        me["business"]!.Str("currency").Should().Be("INR");

        var accounts = (await s.Client.GetAsync("/api/v1/cash-accounts").ContinueWith(t => t.Result.DataAsync()).Unwrap())!.AsArray();
        accounts.Select(a => a!.Str("name")).Should().BeEquivalentTo("Cash in hand", "Bank");
    }

    [DbFact]
    public async Task Refresh_rotates_and_reuse_revokes_the_family()
    {
        var s = await _factory.RegisterAsync();
        var anon = _factory.CreateClient();
        var login = await anon.PostJsonAsync("/api/v1/auth/login", new { email = s.Email, password = s.Password, deviceId = "pixel-8" }).OkDataAsync();
        var refresh = login.Str("refreshToken");

        var rotated = (await anon.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh }).OkDataAsync()).Str("refreshToken");
        rotated.Should().NotBe(refresh);
        (await anon.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = refresh })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await anon.PostJsonAsync("/api/v1/auth/refresh", new { refreshToken = rotated })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [DbFact]
    public async Task Envelopes_for_validation_unauthenticated_and_google_not_configured()
    {
        var anon = _factory.CreateClient();
        var invalid = await anon.PostJsonAsync("/api/v1/auth/register", new { businessName = "", fullName = "x", email = "bad", password = "short" });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await invalid.JsonAsync();
        body["error"]!.Str("code").Should().Be("VALIDATION_ERROR");
        body["error"]!["fields"]!["email"].Should().NotBeNull();
        body["error"]!["traceId"].Should().NotBeNull();

        var noToken = await anon.GetAsync("/api/v1/clients");
        noToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await noToken.ErrorCodeAsync()).Should().Be("UNAUTHENTICATED");

        var google = await anon.GetAsync("/api/v1/auth/google/start");
        google.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await google.ErrorCodeAsync()).Should().Be("GOOGLE_NOT_CONFIGURED");

        (await anon.GetAsync("/health/live")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await anon.GetAsync("/health/ready")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [DbFact]
    public async Task Businesses_are_isolated()
    {
        var a = await _factory.RegisterAsync("Business A");
        var b = await _factory.RegisterAsync("Business B");
        var (_, projectId) = await a.Client.CreateProjectAsync();

        var listB = await (await b.Client.GetAsync("/api/v1/projects")).JsonAsync();
        listB["meta"]!["totalCount"]!.GetValue<int>().Should().Be(0);
        (await b.Client.GetAsync($"/api/v1/projects/{projectId}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await b.Client.GetAsync($"/api/v1/projects/{projectId}/ledger")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [DbFact]
    public async Task Site_supervisor_sees_only_assigned_projects_and_cannot_post()
    {
        var owner = await _factory.RegisterAsync();
        var (_, assigned) = await owner.Client.CreateProjectAsync("Assigned project");
        var (_, other) = await owner.Client.CreateProjectAsync("Other project");
        var (sup, supId) = await _factory.AddMemberAsync(owner.Client, "SiteSupervisor");
        await owner.Client.PostJsonAsync($"/api/v1/projects/{assigned}/assignments", new { userId = supId }).OkDataAsync();

        var list = await (await sup.GetAsync("/api/v1/projects")).JsonAsync();
        list["data"]!.AsArray().Select(p => p!.Str("name")).Should().BeEquivalentTo("Assigned project");
        (await sup.GetAsync($"/api/v1/projects/{other}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await sup.GetAsync($"/api/v1/projects/{assigned}")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Supervisors may draft but not post, and cannot see the business dashboard.
        (await sup.PostJsonAsync("/api/v1/vendors", new { name = "X", openingBalance = 0 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await sup.GetAsync("/api/v1/reports/dashboard")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [DbFact]
    public async Task Viewer_is_read_only()
    {
        var owner = await _factory.RegisterAsync();
        var (viewer, _) = await _factory.AddMemberAsync(owner.Client, "Viewer");
        var write = await viewer.PostJsonAsync("/api/v1/clients", new { name = "Nope" });
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await write.ErrorCodeAsync()).Should().Be("FORBIDDEN");
        (await viewer.PutJsonAsync("/api/v1/business", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
