using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Health;
using HeavenArchitecture.Api.Middleware;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Infrastructure;
using HeavenArchitecture.Infrastructure.Identity;
using HeavenArchitecture.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ----- Logging: structured JSON outside Development -----
if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o =>
    {
        o.IncludeScopes = true;
        o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        o.UseUtcTimestamp = true;
    });
}

// ----- Fail fast on missing secrets outside Development -----
if (!builder.Environment.IsDevelopment())
{
    if (string.IsNullOrWhiteSpace(config["Jwt:SigningKey"]))
        throw new InvalidOperationException("Jwt:SigningKey must be provided via environment (Jwt__SigningKey) or a secret manager.");
    if (string.IsNullOrWhiteSpace(config.GetConnectionString("DefaultConnection")))
        throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be provided via environment (ConnectionStrings__DefaultConnection).");
}

// ----- Layers -----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpCurrentUser>());
builder.Services.AddScoped<ICurrentUserOverride>(sp => sp.GetRequiredService<HttpCurrentUser>());

// ----- MVC -----
builder.Services
    .AddControllers(o =>
    {
        o.Filters.Add<ValidationFilter>();
    })
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    });
builder.Services.Configure<ApiBehaviorOptions>(o => o.SuppressModelStateInvalidFilter = true);
// Multipart limit covers several files per request (each file is still capped by Storage:MaxUploadBytes).
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = (config.GetValue<long?>("Storage:MaxUploadBytes") ?? 25 * 1024 * 1024) * 4);

// ----- Authentication / authorization -----
var jwt = config.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
var google = config.GetSection(GoogleAuthSettings.SectionName).Get<GoogleAuthSettings>() ?? new GoogleAuthSettings();
builder.Services.AddSingleton(google);
var authBuilder = builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(string.IsNullOrEmpty(jwt.SigningKey) ? new string('x', 32) : jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "name",
            RoleClaimType = AppClaims.Role
        };
        o.Events = new JwtBearerEvents
        {
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                ctx.Response.ContentType = "application/json";
                var json = ctx.HttpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(new ApiErrorResponse
                {
                    Error = new ApiError { Code = "UNAUTHENTICATED", Message = "A valid access token is required.", TraceId = ctx.HttpContext.TraceIdentifier }
                }, json));
            },
            OnForbidden = async ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                ctx.Response.ContentType = "application/json";
                var json = ctx.HttpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(new ApiErrorResponse
                {
                    Error = new ApiError { Code = "FORBIDDEN", Message = "Your role does not allow this action.", TraceId = ctx.HttpContext.TraceIdentifier }
                }, json));
            }
        };
    });
if (google.IsConfigured)
{
    // Google OAuth: the handler validates state via a correlation cookie, then signs the external identity into a
    // short-lived cookie that /auth/google/complete exchanges for the app's own JWT + refresh token.
    authBuilder
        .AddCookie(GoogleAuthSettings.ExternalScheme, o =>
        {
            o.Cookie.Name = "wl.external";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.ExpireTimeSpan = TimeSpan.FromMinutes(10);
        })
        .AddGoogle(o =>
        {
            o.ClientId = google.ClientId!;
            o.ClientSecret = google.ClientSecret!;
            o.SignInScheme = GoogleAuthSettings.ExternalScheme;
            o.CallbackPath = "/api/v1/auth/google/callback";
            o.Scope.Add("email");
            o.Scope.Add("profile");
            o.SaveTokens = false;
            o.CorrelationCookie.SameSite = SameSiteMode.Lax;
        });
}
builder.Services.AddAuthorization(Policies.Configure);

// ----- Rate limiting (auth + uploads) -----
var authPerMinute = config.GetValue<int?>("RateLimiting:AuthPerMinute") ?? 10;
var uploadsPerMinute = config.GetValue<int?>("RateLimiting:UploadsPerMinute") ?? 30;
var exportsPerMinute = config.GetValue<int?>("RateLimiting:ExportsPerMinute") ?? 10;
var passwordPerMinute = config.GetValue<int?>("RateLimiting:PasswordPerMinute") ?? 5;
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("password", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = passwordPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("uploads", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst("sub")?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = uploadsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("exports", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirst("sub")?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = exportsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "application/json";
        var json = ctx.HttpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        await ctx.HttpContext.Response.WriteAsync(JsonSerializer.Serialize(new ApiErrorResponse
        {
            Error = new ApiError { Code = "RATE_LIMITED", Message = "Too many requests. Please slow down.", TraceId = ctx.HttpContext.TraceIdentifier }
        }, json), ct);
    };
});

// ----- CORS -----
var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    if (origins.Length == 0) p.SetIsOriginAllowed(_ => builder.Environment.IsDevelopment());
    else p.WithOrigins(origins);
    p.AllowAnyHeader().AllowAnyMethod().WithExposedHeaders("Content-Disposition", "Idempotent-Replayed");
}));

// ----- Health & Swagger -----
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Heaven Architecture WorkLedger API",
        Version = "v1",
        Description = "WorkLedger Operations: clients and projects, quotations, project/vendor/cash ledgers, material bills, payroll, vehicles, assets and overhead, captures, settlements, reports, exports and shares."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the access token from /api/v1/auth/login."
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        { new OpenApiSecuritySchemeReference("Bearer", document), new List<string>() }
    });
    var xml = Path.Combine(AppContext.BaseDirectory, "HeavenArchitecture.Api.xml");
    if (File.Exists(xml)) c.IncludeXmlComments(xml);
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

// ----- Startup tasks: optional migration, development seed, config sanity -----
using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    _ = sp.GetRequiredService<ITokenService>(); // throws early if the signing key is unusable
    var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");

    if (config.GetValue<bool>("Database:MigrateOnStartup"))
    {
        log.LogInformation("Applying database migrations...");
        await sp.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    var seed = sp.GetRequiredService<IOptions<SeedOptions>>().Value;
    if (seed.Enabled)
    {
        try
        {
            await sp.GetRequiredService<DbSeeder>().SeedAsync(seed);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Seeding skipped: database not ready. Run `dotnet ef database update` and restart.");
        }
    }
}

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "WorkLedger v1");
        c.DocumentTitle = "WorkLedger API";
    });
}

if (config.GetValue<bool>("Security:HttpsRedirect"))
    app.UseHttpsRedirection();

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Liveness: process only, no dependencies. Readiness: database reachable. Neither exposes configuration details.
static Task WriteHealth(HttpContext ctx, Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport report)
{
    ctx.Response.ContentType = "application/json";
    return ctx.Response.WriteAsync(JsonSerializer.Serialize(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString())
    }));
}
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = WriteHealth }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready"), ResponseWriter = WriteHealth }).AllowAnonymous();
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready"), ResponseWriter = WriteHealth }).AllowAnonymous();

app.MapControllers();

app.Run();

/// <summary>Exposed for WebApplicationFactory in API tests.</summary>
public partial class Program;
