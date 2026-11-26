using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Interfaces;

public interface IClock
{
    DateTime UtcNow { get; }
    DateOnly TodayUtc => DateOnly.FromDateTime(UtcNow);
}

public interface IPasswordService
{
    string Hash(string password);
    bool Verify(string hash, string password);
}

public sealed record AccessToken(string Token, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken CreateAccessToken(User user, Business business, UserRole role);
    /// <summary>Opaque, high-entropy refresh token handed to the client. Only its hash is stored.</summary>
    string CreateOpaqueToken();
    string Hash(string value);
    TimeSpan RefreshTokenLifetime { get; }
}

public sealed record StoredFile(string StorageKey, long SizeBytes, string Checksum);

public interface IFileStorage
{
    Task<StoredFile> SaveAsync(Stream content, string suggestedFileName, string contentType, CancellationToken ct);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct);
    Task<bool> ExistsAsync(string storageKey, CancellationToken ct);
}

public interface ISignedUrlService
{
    /// <summary>Signs an arbitrary payload with an expiry; the token is URL-safe.</summary>
    string Sign(IDictionary<string, string> payload, TimeSpan lifetime);
    /// <summary>Returns the payload if the signature is valid and not expired; otherwise null.</summary>
    IDictionary<string, string>? Verify(string token);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct);
}

/// <summary>Candidate fields extracted from a photo or transcript. Always unverified until a user confirms.</summary>
public sealed record CaptureSuggestion(
    decimal? Amount,
    DateOnly? Date,
    string? Category,
    string? Description,
    string? SupplierOrPayee,
    string? VehicleHint,
    string? ProjectReference,
    decimal? Quantity,
    string? Unit,
    decimal? UnitPrice,
    decimal Confidence,
    string? RawText,
    IReadOnlyList<CaptureSuggestionLine>? Lines = null,
    string? BillNumber = null);

/// <summary>An extracted bill row (item, quantity, unit, rate). Unverified.</summary>
public sealed record CaptureSuggestionLine(string ItemName, decimal Quantity, string Unit, decimal Rate, bool IsReturn);

public interface IOcrProvider
{
    string Name { get; }
    Task<CaptureSuggestion?> ExtractAsync(Stream image, string contentType, CancellationToken ct);
}

public interface ISpeechProvider
{
    string Name { get; }
    /// <summary>Returns a transcript or null when the provider is not configured.</summary>
    Task<string?> TranscribeAsync(Stream audio, string contentType, CancellationToken ct);
}

public interface ITranscriptParser
{
    CaptureSuggestion Parse(string transcript, DateOnly today, IReadOnlyCollection<(Guid Id, string Name)> vehicles);
}

public interface IAuditService
{
    /// <summary>Queues an audit event on the current unit of work. The caller's SaveChanges persists it.</summary>
    void Record(string action, string entityType, Guid entityId, object? before = null, object? after = null, string? reason = null);
}

/// <summary>Writes report documents to spreadsheet bytes (one sheet per table).</summary>
public interface ISpreadsheetWriter
{
    byte[] Write(Common.ReportDocument document);
}
