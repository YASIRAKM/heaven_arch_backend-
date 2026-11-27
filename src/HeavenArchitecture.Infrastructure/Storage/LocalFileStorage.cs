using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HeavenArchitecture.Infrastructure.Storage;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";
    /// <summary>"Local" today; S3/Azure can be plugged in behind IFileStorage later.</summary>
    public string Provider { get; set; } = "Local";
    /// <summary>Root folder for uploads. Must be outside the web root. Defaults to %LOCALAPPDATA%\HeavenArchitecture\storage.</summary>
    public string? LocalPath { get; set; }
    public long MaxUploadBytes { get; set; } = 25 * 1024 * 1024;
    public int MaxPdfPages { get; set; } = 50;
    public int MaxFilesPerRequest { get; set; } = 10;
    public int ExportRetentionHours { get; set; } = 24;
    public int SignedUrlMinutes { get; set; } = 30;
    /// <summary>Secret used to sign attachment and share links. Falls back to the JWT signing key.</summary>
    public string? SigningKey { get; set; }
    public int ShareLinkDefaultHours { get; set; } = 24;
}

/// <summary>Stores uploads on the local disk under a date-partitioned key. Never serves them directly.</summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _root;

    public LocalFileStorage(IOptions<StorageOptions> options)
    {
        _root = ResolveRoot(options.Value.LocalPath);
        Directory.CreateDirectory(_root);
    }

    public static string ResolveRoot(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return Path.GetFullPath(configured);
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(baseDir)) baseDir = Path.Combine(AppContext.BaseDirectory, "data");
        return Path.Combine(baseDir, "HeavenArchitecture", "storage");
    }

    public async Task<StoredFile> SaveAsync(Stream content, string suggestedFileName, string contentType, CancellationToken ct)
    {
        var ext = Path.GetExtension(suggestedFileName);
        if (ext.Length > 10) ext = string.Empty;
        var now = DateTime.UtcNow;
        var key = $"{now:yyyy}/{now:MM}/{now:dd}/{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        using var sha = SHA256.Create();
        await using (var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        await using (var hashing = new CryptoStream(file, sha, CryptoStreamMode.Write))
        {
            await content.CopyToAsync(hashing, ct);
        }
        var size = new FileInfo(fullPath).Length;
        return new StoredFile(key, size, Convert.ToHexString(sha.Hash!).ToLowerInvariant());
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        var fullPath = Resolve(storageKey);
        if (!File.Exists(fullPath)) throw new NotFoundException("Stored file", storageKey);
        Stream s = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(s);
    }

    public Task<bool> ExistsAsync(string storageKey, CancellationToken ct) => Task.FromResult(File.Exists(Resolve(storageKey)));

    private string Resolve(string key)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(_root, StringComparison.OrdinalIgnoreCase))
            throw new NotFoundException("Stored file", key);
        return fullPath;
    }
}

/// <summary>HMAC-SHA256 signed, expiring, URL-safe tokens: base64url(payloadJson) + "." + base64url(signature).</summary>
public sealed class HmacSignedUrlService : ISignedUrlService
{
    private readonly byte[] _key;
    private readonly IClock _clock;

    public HmacSignedUrlService(byte[] key, IClock clock)
    {
        if (key.Length < 32) throw new InvalidOperationException("Signed URL key must be at least 32 bytes.");
        _key = key;
        _clock = clock;
    }

    public string Sign(IDictionary<string, string> payload, TimeSpan lifetime)
    {
        var data = new Dictionary<string, string>(payload)
        {
            ["exp"] = _clock.UtcNow.Add(lifetime).ToString("O")
        };
        var json = JsonSerializer.SerializeToUtf8Bytes(data);
        var body = Base64UrlEncoder.Encode(json);
        var sig = Base64UrlEncoder.Encode(HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(body)));
        return body + "." + sig;
    }

    public IDictionary<string, string>? Verify(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.');
        if (parts.Length != 2) return null;
        byte[] expected;
        byte[] actual;
        try
        {
            expected = HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(parts[0]));
            actual = Base64UrlEncoder.DecodeBytes(parts[1]);
        }
        catch
        {
            return null;
        }
        if (!CryptographicOperations.FixedTimeEquals(expected, actual)) return null;

        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(Base64UrlEncoder.DecodeBytes(parts[0]));
            if (data is null || !data.TryGetValue("exp", out var exp)) return null;
            if (!DateTime.TryParse(exp, null, System.Globalization.DateTimeStyles.RoundtripKind, out var expires)) return null;
            if (expires.ToUniversalTime() < _clock.UtcNow) return null;
            data.Remove("exp");
            return data;
        }
        catch
        {
            return null;
        }
    }
}
