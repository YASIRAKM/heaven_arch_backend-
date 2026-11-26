using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.Api.Controllers;

/// <summary>Multipart form models. Uploads are bound through classes (never bare IFormFile parameters).</summary>
public sealed class FilesUploadForm
{
    /// <summary>One or more files (field name "files").</summary>
    public List<IFormFile> Files { get; set; } = new();
}

public sealed class ProjectAttachmentForm
{
    public List<IFormFile> Files { get; set; } = new();
    public ProjectAttachmentType Type { get; set; } = ProjectAttachmentType.Other;
    public string? Title { get; set; }
}

public sealed class CaptureFilesForm
{
    /// <summary>One or more images or PDFs of the same bill/receipt.</summary>
    public List<IFormFile> Files { get; set; } = new();
    public CaptureTarget Target { get; set; } = CaptureTarget.MaterialBill;
    public Guid? ProjectId { get; set; }
    public Guid? VendorId { get; set; }
}

public sealed class VoiceCaptureForm
{
    /// <summary>Recorded audio (optional when a transcript is supplied).</summary>
    public IFormFile? Audio { get; set; }
    /// <summary>Transcript text, e.g. from on-device speech recognition.</summary>
    public string? Transcript { get; set; }
    public CaptureTarget Target { get; set; } = CaptureTarget.Expense;
    public Guid? ProjectId { get; set; }
    public Guid? VendorId { get; set; }
}

public static class FormHelpers
{
    /// <summary>Buffers uploads so content signatures can be inspected and streams re-read for OCR.</summary>
    public static async Task<List<FileUpload>> BufferAsync(IEnumerable<IFormFile> files, CancellationToken ct)
    {
        var list = new List<FileUpload>();
        foreach (var f in files.Where(f => f.Length > 0))
        {
            var ms = new MemoryStream();
            await f.CopyToAsync(ms, ct);
            ms.Position = 0;
            list.Add(new FileUpload(ms, f.FileName, f.ContentType, f.Length));
        }
        if (list.Count == 0) throw new FileUploadException("At least one non-empty file is required (form field 'files').");
        return list;
    }

    public static void Dispose(IEnumerable<FileUpload> files)
    {
        foreach (var f in files) f.Content.Dispose();
    }
}
