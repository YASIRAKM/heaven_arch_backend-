using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Common;

public enum DocumentKind { Quotation, Settlement }

/// <summary>
/// Allocates per-business document numbers. Uses the Business concurrency stamp so two
/// concurrent requests can never receive the same sequence value.
/// </summary>
public sealed class DocumentNumberService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;

    public DocumentNumberService(IAppDbContext db, ICurrentUser user, IClock clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    /// <summary>Reserves the next number. Call inside the caller's transaction.</summary>
    public async Task<string> NextAsync(DocumentKind kind, CancellationToken ct)
    {
        var businessId = _user.RequireBusinessId();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var business = await _db.Businesses.FirstOrDefaultAsync(b => b.Id == businessId, ct)
                ?? throw new NotFoundException("Business", businessId);

            int seq;
            string prefix;
            if (kind == DocumentKind.Quotation)
            {
                seq = business.NextQuotationSequence;
                prefix = business.QuotationNumberPrefix;
                business.NextQuotationSequence = seq + 1;
            }
            else
            {
                seq = business.NextSettlementSequence;
                prefix = business.SettlementNumberPrefix;
                business.NextSettlementSequence = seq + 1;
            }
            business.ConcurrencyStamp = Guid.NewGuid();

            try
            {
                await _db.SaveChangesAsync(ct);
                return DocumentNumber.Format(prefix, _clock.UtcNow.Year, seq);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another request won the race; reload and try again.
                await _db.ReloadAsync(business, ct);
            }
        }
        throw new ConflictException("Could not allocate a document number. Please retry.");
    }
}
