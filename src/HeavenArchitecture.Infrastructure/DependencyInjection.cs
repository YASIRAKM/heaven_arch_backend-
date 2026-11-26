using System.Text;
using HeavenArchitecture.Application.Features.Exports;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Infrastructure.Capture;
using HeavenArchitecture.Infrastructure.Identity;
using HeavenArchitecture.Infrastructure.Jobs;
using HeavenArchitecture.Infrastructure.Pdf;
using HeavenArchitecture.Infrastructure.Persistence;
using HeavenArchitecture.Infrastructure.Services;
using HeavenArchitecture.Infrastructure.Spreadsheet;
using HeavenArchitecture.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HeavenArchitecture.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // ----- Persistence -----
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

        services.AddDbContext<AppDbContext>(options => options.UseWorkLedgerMySql(connectionString));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<DbSeeder>();
        services.Configure<SeedOptions>(configuration.GetSection("Seed"));

        // ----- Identity -----
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IEmailSender, LoggingEmailSender>();

        // ----- Storage & signed links -----
        services.Configure<StorageOptions>(configuration.GetSection(StorageOptions.SectionName));
        services.AddSingleton<IFileStorage, LocalFileStorage>();
        services.AddSingleton<ISignedUrlService>(sp =>
        {
            var storage = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            var jwt = sp.GetRequiredService<IOptions<JwtOptions>>().Value;
            var key = string.IsNullOrWhiteSpace(storage.SigningKey) ? jwt.SigningKey : storage.SigningKey;
            return new HmacSignedUrlService(Encoding.UTF8.GetBytes(key), sp.GetRequiredService<IClock>());
        });
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            return new UploadLimits { MaxUploadBytes = o.MaxUploadBytes, SignedUrlMinutes = o.SignedUrlMinutes, MaxPdfPages = o.MaxPdfPages, MaxFilesPerRequest = o.MaxFilesPerRequest };
        });
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<StorageOptions>>().Value;
            return new ExportLimits { DefaultShareHours = o.ShareLinkDefaultHours, ExportRetentionHours = o.ExportRetentionHours };
        });

        // ----- Documents -----
        services.AddSingleton<IPdfRenderer, QuestPdfRenderer>();
        services.AddSingleton<ISpreadsheetWriter, ClosedXmlSpreadsheetWriter>();

        // ----- Capture providers (pluggable; "None" by default) -----
        services.Configure<CaptureOptions>(configuration.GetSection(CaptureOptions.SectionName));
        services.AddSingleton<IOcrProvider>(sp => ResolveOcr(sp.GetRequiredService<IOptions<CaptureOptions>>().Value.OcrProvider));
        services.AddSingleton<ISpeechProvider>(sp => ResolveSpeech(sp.GetRequiredService<IOptions<CaptureOptions>>().Value.SpeechProvider));
        services.AddSingleton<ITranscriptParser, RuleBasedTranscriptParser>();

        // ----- Background jobs -----
        services.AddHostedService<MaintenanceJob>();

        return services;
    }

    private static IOcrProvider ResolveOcr(string name) => name?.Trim().ToLowerInvariant() switch
    {
        "none" or "" or null => new NoneOcrProvider(),
        _ => throw new InvalidOperationException($"Unknown OCR provider '{name}'. Implement IOcrProvider and register it here.")
    };

    private static ISpeechProvider ResolveSpeech(string name) => name?.Trim().ToLowerInvariant() switch
    {
        "none" or "" or null => new NoneSpeechProvider(),
        _ => throw new InvalidOperationException($"Unknown speech provider '{name}'. Implement ISpeechProvider and register it here.")
    };
}
