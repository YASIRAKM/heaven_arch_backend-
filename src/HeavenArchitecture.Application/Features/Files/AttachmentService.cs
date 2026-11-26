using System.Text;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Files;

public sealed record AttachmentDto(Guid Id, string OriginalFileName, string ContentType, long SizeBytes, int? PageCount, string OwnerType, Guid? OwnerId, string Url, DateTime CreatedAtUtc);

public sealed record AttachmentContent(Stream Content, string ContentType, string FileName);

public sealed class UploadLimits
{
    public long MaxUploadBytes { get; set; } = 25 * 1024 * 1024;
    public int MaxPdfPages { get; set; } = 50;
    public int MaxFilesPerRequest { get; set; } = 10;
    public int SignedUrlMinutes { get; set; } = 30;
    /// <summary>Path template for signed links, e.g. "/api/v1/files/{id}?token={token}".</summary>
    public string FileUrlTemplate { get; set; } = "/api/v1/files/{id}?token={token}";
}

public enum UploadKind { Image, Pdf, ImageOrPdf, Audio }

/// <summary>
/// Validates (type, extension, signature, size, page count, active content) and stores uploads privately.
/// Files are served only through authorized endpoints or short-lived signed links.
/// </summary>
public sealed class AttachmentService
{
    private static readonly Dictionary<string, (string[] Extensions, byte[][] Signatures)> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = (new[] { ".jpg", ".jpeg" }, new[] { new byte[] { 0xFF, 0xD8, 0xFF } }),
        ["image/png"] = (new[] { ".png" }, new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47 } }),
        ["image/webp"] = (new[] { ".webp" }, new[] { new byte[] { 0x52, 0x49, 0x46, 0x46 } }),
        ["image/heic"] = (new[] { ".heic", ".heif" }, Array.Empty<byte[]>())
    };

    private static readonly byte[] PdfSignature = { 0x25, 0x50, 0x44, 0x46 };

    public static readonly IReadOnlySet<string> AudioTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "audio/mpeg", "audio/mp3", "audio/mp4", "audio/m4a", "audio/x-m4a", "audio/aac", "audio/wav", "audio/x-wav", "audio/ogg", "audio/webm", "audio/flac"
    };

    private readonly IAppDbContext _db;
    private readonly IFileStorage _storage;
    private readonly ISignedUrlService _signer;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly UploadLimits _limits;

    public AttachmentService(IAppDbContext db, IFileStorage storage, ISignedUrlService signer, ICurrentUser user, IClock clock, UploadLimits limits)
    {
        _db = db;
        _storage = storage;
        _signer = signer;
        _user = user;
        _clock = clock;
        _limits = limits;
    }

    public UploadLimits Limits => _limits;

    public async Task<List<FileAttachment>> StoreManyAsync(IReadOnlyList<FileUpload> files, UploadKind kind, string ownerType, Guid? ownerId, CancellationToken ct)
    {
        if (files.Count == 0) throw new FileUploadException("At least one file is required.");
        if (files.Count > _limits.MaxFilesPerRequest) throw new FileUploadException($"At most {_limits.MaxFilesPerRequest} files can be uploaded at once.");
        var stored = new List<FileAttachment>();
        foreach (var f in files) stored.Add(await StoreAsync(f, kind, ownerType, ownerId, ct));
        return stored;
    }

    public async Task<FileAttachment> StoreAsync(FileUpload file, UploadKind kind, string ownerType, Guid? ownerId, CancellationToken ct)
    {
        if (file.Length <= 0) throw new FileUploadException($"'{file.FileName}' is empty.");
        if (file.Length > _limits.MaxUploadBytes)
            throw new FileUploadException($"'{file.FileName}' exceeds the maximum size of {_limits.MaxUploadBytes / (1024 * 1024)} MB.");
        if (string.IsNullOrWhiteSpace(file.ContentType)) throw new FileUploadException("Content type is required.");

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        int? pages = null;
        var isPdf = file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase);

        switch (kind)
        {
            case UploadKind.Audio:
                if (!AudioTypes.Contains(file.ContentType)) throw new FileUploadException($"Unsupported audio type '{file.ContentType}'.");
                break;
            case UploadKind.Pdf when !isPdf:
                throw new FileUploadException("Only PDF files are accepted here.");
            case UploadKind.Image when isPdf:
                throw new FileUploadException("Only images (jpeg, png, webp, heic) are accepted here.");
        }

        if (kind != UploadKind.Audio)
        {
            if (isPdf)
            {
                if (ext != ".pdf") throw new FileUploadException($"'{file.FileName}' must have a .pdf extension.");
                pages = await InspectPdfAsync(file, ct);
            }
            else if (Images.TryGetValue(file.ContentType, out var spec))
            {
                if (!spec.Extensions.Contains(ext)) throw new FileUploadException($"'{file.FileName}' extension does not match {file.ContentType}.");
                await EnsureSignatureAsync(file, spec.Signatures, ct);
            }
            else
            {
                throw new FileUploadException($"Unsupported file type '{file.ContentType}'. Allowed: jpeg, png, webp, heic, pdf.");
            }
        }

        var safeName = Path.GetFileName(file.FileName);
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "upload" + ext;
        if (file.Content.CanSeek) file.Content.Seek(0, SeekOrigin.Begin);
        var saved = await _storage.SaveAsync(file.Content, safeName, file.ContentType, ct);
        var a = new FileAttachment
        {
            StorageKey = saved.StorageKey,
            OriginalFileName = safeName,
            ContentType = file.ContentType,
            SizeBytes = saved.SizeBytes,
            Sha256 = saved.Checksum,
            PageCount = pages,
            OwnerType = ownerType,
            OwnerId = ownerId,
            UploadedByUserId = _user.UserId
        };
        _db.FileAttachments.Add(a);
        return a;
    }

    /// <summary>Stores server-generated content (exports, certificates). Optional retention expiry.</summary>
    public async Task<FileAttachment> StoreGeneratedAsync(byte[] content, string fileName, string contentType, string ownerType, Guid ownerId, DateTime? retainUntilUtc, CancellationToken ct)
    {
        using var ms = new MemoryStream(content);
        var saved = await _storage.SaveAsync(ms, fileName, contentType, ct);
        var a = new FileAttachment
        {
            StorageKey = saved.StorageKey,
            OriginalFileName = fileName,
            ContentType = contentType,
            SizeBytes = saved.SizeBytes,
            Sha256 = saved.Checksum,
            OwnerType = ownerType,
            OwnerId = ownerId,
            UploadedByUserId = _user.UserId,
            RetainUntilUtc = retainUntilUtc
        };
        _db.FileAttachments.Add(a);
        return a;
    }

    public async Task<AttachmentDto> GetAsync(Guid id, CancellationToken ct)
        => ToDto(await _db.FileAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Attachment", id));

    public AttachmentDto ToDto(FileAttachment a) => new(a.Id, a.OriginalFileName, a.ContentType, a.SizeBytes, a.PageCount, a.OwnerType, a.OwnerId, SignedUrl(a), a.CreatedAtUtc);

    public string SignedUrl(FileAttachment a)
    {
        var token = _signer.Sign(new Dictionary<string, string> { ["att"] = a.Id.ToString(), ["bid"] = a.BusinessId.ToString() },
            TimeSpan.FromMinutes(_limits.SignedUrlMinutes));
        return _limits.FileUrlTemplate.Replace("{id}", a.Id.ToString()).Replace("{token}", Uri.EscapeDataString(token));
    }

    /// <summary>Resolves a signed file token. Returns the attachment's business id so the caller can set context.</summary>
    public Guid? VerifyFileToken(Guid attachmentId, string token)
    {
        var payload = _signer.Verify(token);
        if (payload is null) return null;
        if (!payload.TryGetValue("att", out var att) || att != attachmentId.ToString()) return null;
        return payload.TryGetValue("bid", out var bid) && Guid.TryParse(bid, out var g) ? g : null;
    }

    public async Task<AttachmentContent> OpenAsync(Guid id, CancellationToken ct)
    {
        var a = await _db.FileAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Attachment", id);
        if (a.RetainUntilUtc is { } until && until < _clock.UtcNow) throw new NotFoundException("This file has expired.");
        return new AttachmentContent(await _storage.OpenReadAsync(a.StorageKey, ct), a.ContentType, a.OriginalFileName);
    }

    private static async Task EnsureSignatureAsync(FileUpload file, byte[][] signatures, CancellationToken ct)
    {
        if (signatures.Length == 0 || !file.Content.CanSeek) return;
        var header = new byte[8];
        file.Content.Seek(0, SeekOrigin.Begin);
        var read = await file.Content.ReadAsync(header, ct);
        file.Content.Seek(0, SeekOrigin.Begin);
        if (!signatures.Any(sig => read >= sig.Length && header.AsSpan(0, sig.Length).SequenceEqual(sig)))
            throw new FileUploadException($"'{file.FileName}' content does not match its declared type.");
    }

    /// <summary>Checks the %PDF signature, counts pages and rejects PDFs with embedded JavaScript or launch actions.</summary>
    private async Task<int> InspectPdfAsync(FileUpload file, CancellationToken ct)
    {
        if (!file.Content.CanSeek) throw new FileUploadException("PDF uploads must be buffered.");
        file.Content.Seek(0, SeekOrigin.Begin);
        using var ms = new MemoryStream();
        await file.Content.CopyToAsync(ms, ct);
        file.Content.Seek(0, SeekOrigin.Begin);
        var bytes = ms.ToArray();
        if (bytes.Length < 4 || !bytes.AsSpan(0, 4).SequenceEqual(PdfSignature))
            throw new FileUploadException($"'{file.FileName}' is not a valid PDF.");

        var text = Encoding.Latin1.GetString(bytes);
        if (text.Contains("/JavaScript", StringComparison.Ordinal) || text.Contains("/JS ", StringComparison.Ordinal) || text.Contains("/Launch", StringComparison.Ordinal))
            throw new FileUploadException($"'{file.FileName}' contains active content (JavaScript or launch actions) and was rejected.");

        var pages = CountPdfPages(text);
        if (pages > _limits.MaxPdfPages) throw new FileUploadException($"'{file.FileName}' has {pages} pages; the limit is {_limits.MaxPdfPages}.");
        return Math.Max(pages, 1);
    }

    public static int CountPdfPages(string pdfText)
    {
        var count = 0;
        var idx = 0;
        while ((idx = pdfText.IndexOf("/Type", idx, StringComparison.Ordinal)) >= 0)
        {
            idx += 5;
            var j = idx;
            while (j < pdfText.Length && (pdfText[j] == ' ' || pdfText[j] == '\r' || pdfText[j] == '\n')) j++;
            if (j + 5 <= pdfText.Length && string.CompareOrdinal(pdfText, j, "/Page", 0, 5) == 0 &&
                (j + 5 == pdfText.Length || !char.IsLetter(pdfText[j + 5])))
                count++;
        }
        return count;
    }
}
