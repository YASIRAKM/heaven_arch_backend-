using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Auth;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.BusinessSettings;

public sealed record BusinessSettingsDto(
    Guid Id,
    string Name,
    string Currency,
    string TimeZoneId,
    string? Address,
    string? Phone,
    string? Email,
    DayOfWeek WeekStartsOn,
    decimal HalfDayUnits,
    decimal LeaveUnits,
    decimal MonthlyToDailyDivisor,
    string QuotationNumberPrefix,
    int NextQuotationSequence,
    string SettlementNumberPrefix,
    int NextSettlementSequence);

public sealed record UpdateBusinessRequest(
    string Name,
    string Currency,
    string TimeZoneId,
    string? Address,
    string? Phone,
    string? Email,
    DayOfWeek WeekStartsOn,
    decimal HalfDayUnits,
    decimal LeaveUnits,
    decimal MonthlyToDailyDivisor,
    string QuotationNumberPrefix,
    string SettlementNumberPrefix);

public sealed record MemberDto(Guid UserId, string FullName, string Email, string? Phone, UserRole Role, bool IsActive, DateTime? LastLoginAtUtc);

public sealed record AddMemberRequest(string Email, string FullName, string? Phone, string? Password, UserRole Role);

public sealed record UpdateMemberRequest(UserRole Role, bool IsActive);

public sealed class UpdateBusinessRequestValidator : AbstractValidator<UpdateBusinessRequest>
{
    public UpdateBusinessRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Currency).NotEmpty().Length(3);
        RuleFor(x => x.TimeZoneId).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.WeekStartsOn).IsInEnum();
        RuleFor(x => x.HalfDayUnits).InclusiveBetween(0, 1);
        RuleFor(x => x.LeaveUnits).InclusiveBetween(0, 1);
        RuleFor(x => x.MonthlyToDailyDivisor).InclusiveBetween(1, 31);
        RuleFor(x => x.QuotationNumberPrefix).NotEmpty().MaximumLength(10).Matches("^[A-Za-z0-9]+$");
        RuleFor(x => x.SettlementNumberPrefix).NotEmpty().MaximumLength(10).Matches("^[A-Za-z0-9]+$");
    }
}

public sealed class AddMemberRequestValidator : AbstractValidator<AddMemberRequest>
{
    public AddMemberRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Password).MinimumLength(8).MaximumLength(128).When(x => !string.IsNullOrEmpty(x.Password));
        RuleFor(x => x.Role).IsInEnum();
    }
}

public sealed class UpdateMemberRequestValidator : AbstractValidator<UpdateMemberRequest>
{
    public UpdateMemberRequestValidator() => RuleFor(x => x.Role).IsInEnum();
}

public sealed class BusinessService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IPasswordService _passwords;
    private readonly ITokenService _tokens;
    private readonly IEmailSender _email;
    private readonly IAuditService _audit;

    public BusinessService(IAppDbContext db, ICurrentUser user, IPasswordService passwords, ITokenService tokens, IEmailSender email, IAuditService audit)
    {
        _db = db;
        _user = user;
        _passwords = passwords;
        _tokens = tokens;
        _email = email;
        _audit = audit;
    }

    public async Task<BusinessSettingsDto> GetAsync(CancellationToken ct) => ToDto(await FindAsync(ct));

    public async Task<BusinessSettingsDto> UpdateAsync(UpdateBusinessRequest r, CancellationToken ct)
    {
        var b = await FindAsync(ct);
        var before = new { b.WeekStartsOn, b.HalfDayUnits, b.LeaveUnits, b.MonthlyToDailyDivisor, b.Currency, b.TimeZoneId };
        b.Name = r.Name.Trim();
        b.Currency = r.Currency.Trim().ToUpperInvariant();
        b.TimeZoneId = r.TimeZoneId.Trim();
        b.Address = r.Address?.Trim();
        b.Phone = r.Phone?.Trim();
        b.Email = r.Email?.Trim().ToLowerInvariant();
        b.WeekStartsOn = r.WeekStartsOn;
        b.HalfDayUnits = r.HalfDayUnits;
        b.LeaveUnits = r.LeaveUnits;
        b.MonthlyToDailyDivisor = r.MonthlyToDailyDivisor;
        b.QuotationNumberPrefix = r.QuotationNumberPrefix.Trim().ToUpperInvariant();
        b.SettlementNumberPrefix = r.SettlementNumberPrefix.Trim().ToUpperInvariant();
        b.ConcurrencyStamp = Guid.NewGuid();
        _audit.Record("business.settings_updated", nameof(Domain.Entities.Business), b.Id, before,
            new { b.WeekStartsOn, b.HalfDayUnits, b.LeaveUnits, b.MonthlyToDailyDivisor, b.Currency, b.TimeZoneId });
        await _db.SaveChangesAsync(ct);
        return ToDto(b);
    }

    public async Task<IReadOnlyList<MemberDto>> MembersAsync(CancellationToken ct)
    {
        var businessId = _user.RequireBusinessId();
        return await _db.Memberships.AsNoTracking().Where(m => m.BusinessId == businessId)
            .OrderBy(m => m.Role).ThenBy(m => m.User.FullName)
            .Select(m => new MemberDto(m.UserId, m.User.FullName, m.User.Email, m.User.Phone, m.Role, m.IsActive && m.User.IsActive, m.User.LastLoginAtUtc))
            .ToListAsync(ct);
    }

    /// <summary>Adds an existing user to the business or creates a new user with a temporary password.</summary>
    public async Task<MemberDto> AddMemberAsync(AddMemberRequest r, CancellationToken ct)
    {
        var businessId = _user.RequireBusinessId();
        var email = AuthService.NormalizeEmail(r.Email);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        string? tempPassword = null;
        if (user is null)
        {
            tempPassword = string.IsNullOrEmpty(r.Password) ? _tokens.CreateOpaqueToken()[..12] : r.Password;
            user = new User { Email = email, FullName = r.FullName.Trim(), Phone = r.Phone?.Trim(), PasswordHash = _passwords.Hash(tempPassword) };
            _db.Users.Add(user);
        }
        else if (await _db.Memberships.AnyAsync(m => m.UserId == user.Id && m.BusinessId == businessId, ct))
        {
            throw ConflictException.Duplicate("This user is already a member of the business.");
        }

        var membership = new UserBusinessMembership { User = user, BusinessId = businessId, Role = r.Role, IsDefault = !await _db.Memberships.AnyAsync(m => m.UserId == user.Id, ct) };
        _db.Memberships.Add(membership);
        _audit.Record("business.member_added", nameof(UserBusinessMembership), membership.Id, after: new { user.Email, r.Role });
        await _db.SaveChangesAsync(ct);

        if (tempPassword is not null && string.IsNullOrEmpty(r.Password))
            await _email.SendAsync(user.Email, "Your WorkLedger account", $"An account was created for you. Temporary password: {tempPassword}", ct);

        return new MemberDto(user.Id, user.FullName, user.Email, user.Phone, membership.Role, true, user.LastLoginAtUtc);
    }

    public async Task<MemberDto> UpdateMemberAsync(Guid userId, UpdateMemberRequest r, CancellationToken ct)
    {
        var businessId = _user.RequireBusinessId();
        var m = await _db.Memberships.Include(x => x.User).FirstOrDefaultAsync(x => x.UserId == userId && x.BusinessId == businessId, ct)
            ?? throw new NotFoundException("Member", userId);
        if (m.Role == UserRole.Owner && (r.Role != UserRole.Owner || !r.IsActive))
        {
            var owners = await _db.Memberships.CountAsync(x => x.BusinessId == businessId && x.Role == UserRole.Owner && x.IsActive, ct);
            if (owners <= 1) throw new BusinessRuleException("A business must keep at least one active owner.");
        }
        var before = new { m.Role, m.IsActive };
        m.Role = r.Role;
        m.IsActive = r.IsActive;
        _audit.Record("business.member_updated", nameof(UserBusinessMembership), m.Id, before, new { m.Role, m.IsActive });
        await _db.SaveChangesAsync(ct);
        return new MemberDto(m.UserId, m.User.FullName, m.User.Email, m.User.Phone, m.Role, m.IsActive && m.User.IsActive, m.User.LastLoginAtUtc);
    }

    private async Task<Domain.Entities.Business> FindAsync(CancellationToken ct)
    {
        var id = _user.RequireBusinessId();
        return await _db.Businesses.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Business", id);
    }

    private static BusinessSettingsDto ToDto(Domain.Entities.Business b) => new(
        b.Id, b.Name, b.Currency, b.TimeZoneId, b.Address, b.Phone, b.Email, b.WeekStartsOn, b.HalfDayUnits, b.LeaveUnits, b.MonthlyToDailyDivisor,
        b.QuotationNumberPrefix, b.NextQuotationSequence, b.SettlementNumberPrefix, b.NextSettlementSequence);
}
