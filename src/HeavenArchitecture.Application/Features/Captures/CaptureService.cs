using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.AssetsAndExpenses;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Features.MaterialBills;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HeavenArchitecture.Application.Features.Captures;

/// <summary>
/// Image/PDF/voice capture. Originals are always kept; extracted values are drafts with provenance. Only an explicit
/// confirm after human review creates and posts a material bill or records an expense.
/// </summary>
public sealed class CaptureService
{
    private readonly IAppDbContext _db;
    private readonly AttachmentService _attachments;
    private readonly IOcrProvider _ocr;
    private readonly ISpeechProvider _speech;
    private readonly ITranscriptParser _parser;
    private readonly MaterialBillService _bills;
    private readonly AssetExpenseService _expenses;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly BusinessContext _business;
    private readonly ProjectAccessService _access;
    private readonly IFileStorage _storage;
    private readonly ILogger<CaptureService> _log;

    public CaptureService(IAppDbContext db, AttachmentService attachments, IOcrProvider ocr, ISpeechProvider speech, ITranscriptParser parser,
        MaterialBillService bills, AssetExpenseService expenses, IAuditService audit, IClock clock, ICurrentUser user, BusinessContext business,
        ProjectAccessService access, IFileStorage storage, ILogger<CaptureService> log)
    {
        _db = db;
        _attachments = attachments;
        _ocr = ocr;
        _speech = speech;
        _parser = parser;
        _bills = bills;
        _expenses = expenses;
        _audit = audit;
        _clock = clock;
        _user = user;
        _business = business;
        _access = access;
        _storage = storage;
        _log = log;
    }

    public async Task<PagedResult<CaptureDto>> ListAsync(CaptureListQuery query, CancellationToken ct)
    {
        var q = _db.CaptureRecords.AsNoTracking();
        if (query.State is { } s) q = q.Where(c => c.State == s);
        if (query.Mode is { } m) q = q.Where(c => c.Mode == m);
        if (query.ProjectId is { } p) q = q.Where(c => c.ProjectId == p);
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null) q = q.Where(c => c.ProjectId != null && allowed.Contains(c.ProjectId.Value));
        var page = await q.OrderByDescending(c => c.CreatedAtUtc).ToPagedAsync(query, ct);
        var files = await FilesAsync(page.Items.Select(c => c.Id).ToList(), ct);
        return page.Map(c => ToDto(c, files.GetValueOrDefault(c.Id) ?? new List<FileAttachment>()));
    }

    public async Task<CaptureDto> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        await _access.EnsureCanAccessAsync(c.ProjectId, ct);
        return ToDto(c, (await FilesAsync(new List<Guid> { id }, ct)).GetValueOrDefault(id) ?? new List<FileAttachment>());
    }

    /// <summary>Images or PDFs (one bill may span several files).</summary>
    public async Task<CaptureDto> CreateFromFilesAsync(FileCaptureCommand cmd, CancellationToken ct)
    {
        await CheckRefsAsync(cmd.ProjectId, cmd.VendorId, ct);
        var capture = new CaptureRecord { Mode = cmd.Mode, Target = cmd.Target, ProjectId = cmd.ProjectId, VendorId = cmd.VendorId, State = CaptureState.Processing, Provider = _ocr.Name };
        var kind = cmd.Mode == CaptureMode.Pdf ? UploadKind.Pdf : UploadKind.Image;
        var stored = await _attachments.StoreManyAsync(cmd.Files, kind, nameof(CaptureRecord), capture.Id, ct);
        _db.CaptureRecords.Add(capture);

        await ExtractAsync(capture, cmd.Files.Select((f, i) => (f.Content, stored[i].ContentType)).ToList(), ct);
        await _db.SaveChangesAsync(ct);
        return await GetAsync(capture.Id, ct);
    }

    public async Task<CaptureDto> CreateFromVoiceAsync(VoiceCaptureCommand cmd, CancellationToken ct)
    {
        if (cmd.Audio is null && string.IsNullOrWhiteSpace(cmd.Transcript)) throw new ValidationException("audio", "Provide an audio file or a transcript.");
        await CheckRefsAsync(cmd.ProjectId, cmd.VendorId, ct);
        var capture = new CaptureRecord { Mode = CaptureMode.Voice, Target = cmd.Target, ProjectId = cmd.ProjectId, VendorId = cmd.VendorId, State = CaptureState.Processing, Provider = _speech.Name };
        if (cmd.Audio is not null) await _attachments.StoreAsync(cmd.Audio, UploadKind.Audio, nameof(CaptureRecord), capture.Id, ct);
        _db.CaptureRecords.Add(capture);

        var transcript = cmd.Transcript?.Trim();
        if (string.IsNullOrEmpty(transcript) && cmd.Audio is not null)
        {
            try
            {
                if (cmd.Audio.Content.CanSeek) cmd.Audio.Content.Seek(0, SeekOrigin.Begin);
                transcript = await _speech.TranscribeAsync(cmd.Audio.Content, cmd.Audio.ContentType, ct);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Speech provider {Provider} failed for capture {CaptureId}.", _speech.Name, capture.Id);
                capture.ProcessingError = "Transcription failed; the audio is kept. Enter the details manually or reprocess later.";
            }
        }

        if (string.IsNullOrWhiteSpace(transcript))
        {
            capture.ProcessingError ??= "No transcript available (speech provider not configured). Enter the details manually.";
            capture.OriginalFieldsJson = Json.Write(EmptyDraft(capture));
        }
        else
        {
            capture.Transcript = transcript;
            var suggestion = _parser.Parse(transcript, await _business.TodayAsync(ct), await VehiclesAsync(ct));
            capture.OriginalFieldsJson = Json.Write(FromSuggestion(capture, suggestion));
            capture.Confidence = suggestion.Confidence;
        }
        capture.ReviewedFieldsJson = capture.OriginalFieldsJson;
        capture.State = CaptureState.NeedsReview;
        await _db.SaveChangesAsync(ct);
        return await GetAsync(capture.Id, ct);
    }

    public async Task<CaptureDto> ReviewAsync(Guid id, ReviewCaptureRequest request, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        await _access.EnsureCanAccessAsync(c.ProjectId, ct);
        if (c.State is CaptureState.Confirmed or CaptureState.Rejected) throw new InvalidStateException($"A {c.State.ToString().ToLowerInvariant()} capture cannot be reviewed.");
        await CheckRefsAsync(request.Fields.ProjectId, request.Fields.VendorId, ct);
        if (request.Target is { } t) c.Target = t;
        c.ReviewedFieldsJson = Json.Write(request.Fields);
        c.ProjectId = request.Fields.ProjectId;
        c.VendorId = request.Fields.VendorId;
        c.ReviewedAtUtc = _clock.UtcNow;
        c.ReviewerUserId = _user.UserId;
        c.State = CaptureState.NeedsReview;
        _audit.Record("capture.reviewed", nameof(CaptureRecord), c.Id, after: new { c.Target, c.ProjectId, c.VendorId });
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Idempotent. Creates and posts the material bill, or records the expense, from the reviewed draft.</summary>
    public async Task<CaptureDto> ConfirmAsync(Guid id, ConfirmCaptureRequest request, CancellationToken ct)
    {
        await _db.InTransactionAsync(async token =>
        {
            var c = await FindAsync(id, token);
            await _access.EnsureCanAccessAsync(c.ProjectId, token);
            if (c.State == CaptureState.Confirmed) return 0;
            if (c.State == CaptureState.Rejected) throw new InvalidStateException("A rejected capture cannot be confirmed.");
            if (c.ReviewedAtUtc is null) throw new InvalidStateException("Review the capture before confirming it.");
            var draft = Json.Read<CaptureDraft>(c.ReviewedFieldsJson) ?? throw new ValidationException("fields", "The capture has no reviewed fields.");

            if (c.Target == CaptureTarget.MaterialBill)
            {
                var errors = new Dictionary<string, string[]>();
                if (draft.VendorId is null) errors["vendorId"] = new[] { "Choose the vendor." };
                if (string.IsNullOrWhiteSpace(draft.BillNumber)) errors["billNumber"] = new[] { "Bill number is required." };
                if (draft.Date is null) errors["date"] = new[] { "Bill date is required." };
                if (draft.Lines.Count == 0) errors["lines"] = new[] { "Add at least one line." };
                if (request.ConfirmedNetAmount is null) errors["confirmedNetAmount"] = new[] { "Confirm the final bill total." };
                if (errors.Count > 0) throw new ValidationException(errors);

                var billRequest = new MaterialBillRequest(draft.ProjectId, draft.VendorId!.Value, draft.BillNumber!, draft.Date!.Value, draft.Category, null,
                    draft.Freight, draft.Loading, draft.OtherCharges, draft.OtherAdjustment, draft.Rounding, draft.Notes,
                    draft.Lines.Select((l, i) => new MaterialBillLineRequest(l.ItemName, l.Quantity, l.Unit, l.Rate, l.IsReturn, i + 1)).ToList());
                var bill = await _bills.CreateAsync(billRequest, c.Mode, c.Id, token);
                await _bills.PostAsync(bill.Id, new PostMaterialBillRequest(request.ConfirmedNetAmount!.Value), token);
                c.ResultMaterialBillId = bill.Id;
            }
            else
            {
                var amount = draft.Amount ?? (draft.Lines.Count > 0 ? Money.Round(draft.Lines.Sum(l => l.Quantity * l.Rate)) : null);
                var errors = new Dictionary<string, string[]>();
                if (amount is null or <= 0) errors["amount"] = new[] { "Amount must be greater than zero." };
                if (draft.Date is null) errors["date"] = new[] { "Date is required." };
                if (string.IsNullOrWhiteSpace(draft.Category)) errors["category"] = new[] { "Category is required." };
                if (errors.Count > 0) throw new ValidationException(errors);

                var kind = draft.ExpenseKind ?? (draft.ProjectId is null ? AssetExpenseKind.Overhead : AssetExpenseKind.SiteExpense);
                var attachment = await _db.FileAttachments.Where(f => f.OwnerType == nameof(CaptureRecord) && f.OwnerId == c.Id).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(token);
                var expense = await _expenses.CreateAsync(new AssetExpenseRequest(kind, draft.ExpenseName ?? draft.Category!, draft.Category!, draft.Date!.Value, 1, amount!.Value,
                    draft.VendorId, draft.VendorName, null, attachment, draft.ProjectId, null, request.CashAccountId, null, draft.Notes, request.PaidFromCashAccount), c.Mode, token);
                c.ResultExpenseId = expense.Id;
            }

            c.State = CaptureState.Confirmed;
            c.ConfirmedAtUtc = _clock.UtcNow;
            _audit.Record("capture.confirmed", nameof(CaptureRecord), c.Id, after: new { c.Mode, c.Target, c.ResultMaterialBillId, c.ResultExpenseId });
            await _db.SaveChangesAsync(token);
            return 1;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<CaptureDto> RejectAsync(Guid id, RejectCaptureRequest request, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        await _access.EnsureCanAccessAsync(c.ProjectId, ct);
        if (c.State == CaptureState.Confirmed) throw new InvalidStateException("A confirmed capture cannot be rejected; void the posted record instead.");
        if (c.State != CaptureState.Rejected)
        {
            c.State = CaptureState.Rejected;
            c.RejectedAtUtc = _clock.UtcNow;
            c.RejectReason = request.Reason.Trim();
            _audit.Record("capture.rejected", nameof(CaptureRecord), c.Id, reason: c.RejectReason);
            await _db.SaveChangesAsync(ct);
        }
        return await GetAsync(id, ct);
    }

    /// <summary>Re-runs extraction on the stored originals. Never creates a second posted record.</summary>
    public async Task<CaptureDto> ReprocessAsync(Guid id, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        await _access.EnsureCanAccessAsync(c.ProjectId, ct);
        if (c.State is CaptureState.Confirmed or CaptureState.Rejected) throw new InvalidStateException("Only unconfirmed captures can be reprocessed.");
        var files = (await FilesAsync(new List<Guid> { id }, ct)).GetValueOrDefault(id) ?? new List<FileAttachment>();
        if (c.Mode == CaptureMode.Voice && !string.IsNullOrWhiteSpace(c.Transcript))
        {
            var suggestion = _parser.Parse(c.Transcript, await _business.TodayAsync(ct), await VehiclesAsync(ct));
            c.OriginalFieldsJson = Json.Write(FromSuggestion(c, suggestion));
            c.Confidence = suggestion.Confidence;
            c.ProcessingError = null;
        }
        else
        {
            var streams = new List<(Stream, string)>();
            foreach (var f in files.Where(f => f.ContentType.StartsWith("image/") || f.ContentType == "application/pdf"))
                streams.Add((await _storage.OpenReadAsync(f.StorageKey, ct), f.ContentType));
            try { await ExtractAsync(c, streams, ct); }
            finally { foreach (var (s, _) in streams) await s.DisposeAsync(); }
        }
        _audit.Record("capture.reprocessed", nameof(CaptureRecord), c.Id, after: new { c.Provider, c.Confidence });
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    // ---------- helpers ----------

    private async Task ExtractAsync(CaptureRecord capture, IReadOnlyList<(Stream Content, string ContentType)> files, CancellationToken ct)
    {
        CaptureSuggestion? suggestion = null;
        try
        {
            foreach (var (content, type) in files)
            {
                if (content.CanSeek) content.Seek(0, SeekOrigin.Begin);
                suggestion ??= await _ocr.ExtractAsync(content, type, ct);
            }
            capture.ProcessingError = suggestion is null ? $"No OCR provider configured ({_ocr.Name}). The original is stored; enter the details manually." : null;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "OCR provider {Provider} failed for capture {CaptureId}.", _ocr.Name, capture.Id);
            capture.ProcessingError = "OCR failed; the original is kept. Enter the details manually or reprocess later.";
        }
        var draft = suggestion is null ? EmptyDraft(capture) : FromSuggestion(capture, suggestion);
        capture.OriginalFieldsJson = Json.Write(draft);
        capture.ReviewedFieldsJson ??= capture.OriginalFieldsJson;
        capture.Confidence = suggestion?.Confidence;
        capture.State = CaptureState.NeedsReview;
    }

    private static CaptureDraft EmptyDraft(CaptureRecord c)
        => new(c.VendorId, null, c.ProjectId, null, null, null, 0, 0, 0, 0, 0, Array.Empty<CaptureDraftLine>(),
            c.Target == CaptureTarget.Expense ? (c.ProjectId is null ? AssetExpenseKind.Overhead : AssetExpenseKind.SiteExpense) : null, null, null, null);

    private static CaptureDraft FromSuggestion(CaptureRecord c, CaptureSuggestion s)
    {
        var lines = s.Lines?.Select(l => new CaptureDraftLine(l.ItemName, l.Quantity, l.Unit, l.Rate, l.IsReturn)).ToList() ?? new List<CaptureDraftLine>();
        if (lines.Count == 0 && c.Target == CaptureTarget.MaterialBill && s.Amount is { } amount)
        {
            var qty = s.Quantity ?? 1m;
            var rate = s.UnitPrice ?? (qty == 0 ? amount : Money.Round(amount / qty));
            lines.Add(new CaptureDraftLine(s.Description ?? s.Category ?? "Item", qty, s.Unit ?? "NOS", rate, false));
        }
        return new CaptureDraft(c.VendorId, s.SupplierOrPayee, c.ProjectId, s.BillNumber, s.Date, s.Category, 0, 0, 0, 0, 0, lines,
            c.Target == CaptureTarget.Expense ? (c.ProjectId is null ? AssetExpenseKind.Overhead : AssetExpenseKind.SiteExpense) : null,
            s.Description, s.Amount, s.RawText is null ? null : $"Extracted from: {s.RawText}");
    }

    private CaptureDto ToDto(CaptureRecord c, List<FileAttachment> files)
    {
        var reviewed = Json.Read<CaptureDraft>(c.ReviewedFieldsJson);
        decimal? net = null;
        if (reviewed is not null && c.Target == CaptureTarget.MaterialBill && reviewed.Lines.Count > 0)
        {
            try
            {
                net = MaterialBillCalculator.Calculate(
                    reviewed.Lines.Select((l, i) => new BillLineInput(l.ItemName, l.Quantity, l.Unit, l.Rate, l.IsReturn, i + 1)),
                    new BillCharges(reviewed.Freight, reviewed.Loading, reviewed.OtherCharges, reviewed.OtherAdjustment, reviewed.Rounding)).NetAmount;
            }
            catch (DomainException) { net = null; }
        }
        return new CaptureDto(c.Id, c.Mode, c.Target, c.State, c.ProjectId, c.VendorId, c.Transcript, c.Provider, c.Confidence, c.ProcessingError,
            Json.Read<CaptureDraft>(c.OriginalFieldsJson), reviewed, net, files.Select(_attachments.ToDto).ToList(), c.ReviewerUserId, c.ReviewedAtUtc,
            c.ConfirmedAtUtc, c.RejectedAtUtc, c.RejectReason, c.ResultMaterialBillId, c.ResultExpenseId, c.CreatedAtUtc);
    }

    private async Task<Dictionary<Guid, List<FileAttachment>>> FilesAsync(List<Guid> captureIds, CancellationToken ct)
        => (await _db.FileAttachments.AsNoTracking().Where(f => f.OwnerType == nameof(CaptureRecord) && f.OwnerId != null && captureIds.Contains(f.OwnerId.Value))
            .OrderBy(f => f.CreatedAtUtc).ToListAsync(ct)).GroupBy(f => f.OwnerId!.Value).ToDictionary(g => g.Key, g => g.ToList());

    private async Task CheckRefsAsync(Guid? projectId, Guid? vendorId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        if (projectId is { } pid && !await _db.Projects.AnyAsync(p => p.Id == pid, ct)) throw new NotFoundException("Project", pid);
        if (vendorId is { } vid && !await _db.Vendors.AnyAsync(v => v.Id == vid, ct)) throw new NotFoundException("Vendor", vid);
    }

    private async Task<CaptureRecord> FindAsync(Guid id, CancellationToken ct)
        => await _db.CaptureRecords.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Capture", id);

    private async Task<IReadOnlyCollection<(Guid Id, string Name)>> VehiclesAsync(CancellationToken ct)
        => (await _db.Vehicles.AsNoTracking().Where(v => v.Status == VehicleStatus.Active).Select(v => new { v.Id, v.Name, v.RegistrationNumber }).ToListAsync(ct))
            .Select(v => (v.Id, $"{v.RegistrationNumber} {v.Name}")).ToList();
}
