using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HeavenArchitecture.Application.Features.Auth;

public sealed class AuthService
{
    private readonly IAppDbContext _db;
    private readonly IPasswordService _passwords;
    private readonly ITokenService _tokens;
    private readonly ICurrentUser _current;
    private readonly IClock _clock;
    private readonly IEmailSender _email;
    private readonly IAuditService _audit;
    private readonly ILogger<AuthService> _log;

    public AuthService(
        IAppDbContext db,
        IPasswordService passwords,
        ITokenService tokens,
        ICurrentUser current,
        IClock clock,
        IEmailSender email,
        IAuditService audit,
        ILogger<AuthService> log)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _current = current;
        _clock = clock;
        _email = email;
        _audit = audit;
        _log = log;
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
            throw ConflictException.Duplicate("An account with this email already exists.");

        var now = _clock.UtcNow;
        var user = new User
        {
            Email = email,
            FullName = request.FullName.Trim(),
            Phone = request.Phone?.Trim(),
            PasswordHash = _passwords.Hash(request.Password),
            IsActive = true
        };
        var business = new Business
        {
            Name = request.BusinessName.Trim(),
            Currency = string.IsNullOrWhiteSpace(request.Currency) ? "INR" : request.Currency.Trim().ToUpperInvariant(),
            TimeZoneId = string.IsNullOrWhiteSpace(request.TimeZoneId) ? "Asia/Kolkata" : request.TimeZoneId.Trim(),
            Email = email,
            Phone = request.Phone?.Trim()
        };
        var membership = new UserBusinessMembership
        {
            User = user,
            Business = business,
            Role = UserRole.Owner,
            IsDefault = true
        };

        return await _db.InTransactionAsync(async token =>
        {
            _db.Users.Add(user);
            _db.Businesses.Add(business);
            _db.Memberships.Add(membership);
            foreach (var account in DefaultCashAccounts(business.Id, DateOnly.FromDateTime(now))) _db.CashAccounts.Add(account);
            user.LastLoginAtUtc = now;
            var response = await IssueTokensAsync(user, business, UserRole.Owner, Guid.NewGuid(), token);
            await _db.SaveChangesAsync(token);
            return response;
        }, ct);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _db.Users
            .Include(u => u.Memberships.Where(m => m.IsActive))
            .ThenInclude(m => m.Business)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user is null || !user.IsActive || !_passwords.Verify(user.PasswordHash, request.Password))
            throw new UnauthenticatedException("Invalid email or password.");

        var membership = PickMembership(user, request.BusinessId);
        user.LastLoginAtUtc = _clock.UtcNow;
        var response = await IssueTokensAsync(user, membership.Business, membership.Role, Guid.NewGuid(), ct, request.DeviceId);
        await _db.SaveChangesAsync(ct);
        return response;
    }

    /// <summary>
    /// Google sign-in. Links a verified Google account to an existing WorkLedger user (by Google subject, then verified email).
    /// It never creates a business; people must be registered or invited first.
    /// </summary>
    public async Task<AuthResponse> ExternalLoginAsync(string provider, string subject, string email, bool emailVerified, string? fullName, string? deviceId, CancellationToken ct)
    {
        if (!emailVerified) throw new UnauthenticatedException($"Your {provider} email address is not verified.");
        var normalized = NormalizeEmail(email);
        var user = await _db.Users
            .Include(u => u.Memberships.Where(m => m.IsActive))
            .ThenInclude(m => m.Business)
            .FirstOrDefaultAsync(u => u.GoogleSubject == subject || u.Email == normalized, ct)
            ?? throw new ForbiddenException("No WorkLedger account exists for this Google email. Ask the business owner to add you first.");
        if (!user.IsActive) throw new UnauthenticatedException("This account is inactive.");
        if (user.GoogleSubject is not null && user.GoogleSubject != subject)
            throw new UnauthenticatedException("This account is linked to a different Google identity.");

        var linked = user.GoogleSubject is null;
        user.GoogleSubject = subject;
        user.EmailConfirmed = true;
        if (string.IsNullOrWhiteSpace(user.FullName) && !string.IsNullOrWhiteSpace(fullName)) user.FullName = fullName.Trim();
        user.LastLoginAtUtc = _clock.UtcNow;
        var membership = PickMembership(user, null);
        if (linked) _audit.Record("auth.google_linked", nameof(User), user.Id, after: new { provider, user.Email });
        var response = await IssueTokensAsync(user, membership.Business, membership.Role, Guid.NewGuid(), ct, deviceId);
        await _db.SaveChangesAsync(ct);
        return response;
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var hash = _tokens.Hash(request.RefreshToken);
        var stored = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null)
            throw new UnauthenticatedException("Refresh token is invalid.");

        var now = _clock.UtcNow;
        if (stored.RevokedAtUtc is not null)
        {
            // Reuse of a rotated token: assume compromise and revoke the whole family.
            _log.LogWarning("Refresh token reuse detected for user {UserId}; revoking family {FamilyId}.", stored.UserId, stored.FamilyId);
            await _db.RefreshTokens
                .Where(t => t.FamilyId == stored.FamilyId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
            throw new UnauthenticatedException("Refresh token has been revoked.");
        }
        if (stored.ExpiresAtUtc <= now)
            throw new UnauthenticatedException("Refresh token has expired.");

        var user = await _db.Users
            .Include(u => u.Memberships.Where(m => m.IsActive))
            .ThenInclude(m => m.Business)
            .FirstOrDefaultAsync(u => u.Id == stored.UserId, ct)
            ?? throw new UnauthenticatedException("User no longer exists.");
        if (!user.IsActive) throw new UnauthenticatedException("User is inactive.");

        var membership = user.Memberships.FirstOrDefault(m => m.BusinessId == stored.BusinessId)
            ?? throw new UnauthenticatedException("Business membership no longer active.");

        stored.RevokedAtUtc = now;
        var response = await IssueTokensAsync(user, membership.Business, membership.Role, stored.FamilyId, ct, stored.DeviceId);
        stored.ReplacedByTokenHash = _tokens.Hash(response.RefreshToken);
        await _db.SaveChangesAsync(ct);
        return response;
    }

    public async Task LogoutAsync(LogoutRequest request, CancellationToken ct)
    {
        var userId = _current.RequireUserId();
        var now = _clock.UtcNow;
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var hash = _tokens.Hash(request.RefreshToken);
            await _db.RefreshTokens
                .Where(t => t.UserId == userId && t.TokenHash == hash && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
        }
        else
        {
            await _db.RefreshTokens
                .Where(t => t.UserId == userId && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
        }
    }

    public async Task<AuthResponse> SwitchBusinessAsync(SwitchBusinessRequest request, CancellationToken ct)
    {
        var user = await LoadCurrentUserAsync(ct);
        var membership = user.Memberships.FirstOrDefault(m => m.BusinessId == request.BusinessId)
            ?? throw new ForbiddenException("You are not a member of that business.");
        var response = await IssueTokensAsync(user, membership.Business, membership.Role, Guid.NewGuid(), ct);
        await _db.SaveChangesAsync(ct);
        return response;
    }

    public async Task<MeResponse> MeAsync(CancellationToken ct)
    {
        var user = await LoadCurrentUserAsync(ct);
        var businessId = _current.RequireBusinessId();
        var membership = user.Memberships.First(m => m.BusinessId == businessId);
        var b = membership.Business;
        return new MeResponse(
            user.Id, user.FullName, user.Email, user.Phone, membership.Role,
            new BusinessSummaryDto(b.Id, b.Name, b.Currency, b.TimeZoneId),
            user.Memberships.Select(m => new MembershipDto(m.BusinessId, m.Business.Name, m.Role, m.IsDefault)).ToList());
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await LoadCurrentUserAsync(ct);
        if (!_passwords.Verify(user.PasswordHash, request.CurrentPassword))
            throw new ValidationException("currentPassword", "Current password is incorrect.");
        user.PasswordHash = _passwords.Hash(request.NewPassword);
        var now = _clock.UtcNow;
        await _db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email && u.IsActive, ct);
        if (user is null) return; // Do not reveal whether the account exists.

        var token = _tokens.CreateOpaqueToken();
        user.PasswordResetTokenHash = _tokens.Hash(token);
        user.PasswordResetExpiresAtUtc = _clock.UtcNow.AddHours(1);
        await _db.SaveChangesAsync(ct);

        await _email.SendAsync(user.Email, "WorkLedger password reset",
            $"Use this code to reset your password (valid for 1 hour): {token}", ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var email = NormalizeEmail(request.Email);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        var hash = _tokens.Hash(request.Token);
        if (user is null || user.PasswordResetTokenHash != hash || user.PasswordResetExpiresAtUtc is null || user.PasswordResetExpiresAtUtc < _clock.UtcNow)
            throw new ValidationException("token", "Reset token is invalid or has expired.");

        user.PasswordHash = _passwords.Hash(request.NewPassword);
        user.PasswordResetTokenHash = null;
        user.PasswordResetExpiresAtUtc = null;
        var now = _clock.UtcNow;
        await _db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAtUtc, now), ct);
        await _db.SaveChangesAsync(ct);
    }

    private async Task<User> LoadCurrentUserAsync(CancellationToken ct)
    {
        var userId = _current.RequireUserId();
        return await _db.Users
            .Include(u => u.Memberships.Where(m => m.IsActive))
            .ThenInclude(m => m.Business)
            .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct)
            ?? throw new UnauthenticatedException("User no longer exists.");
    }

    /// <summary>Every new business starts with a cash and a bank account so postings work immediately.</summary>
    public static IEnumerable<CashAccount> DefaultCashAccounts(Guid businessId, DateOnly openingDate) => new[]
    {
        new CashAccount { BusinessId = businessId, Name = "Cash in hand", Type = CashAccountType.Cash, OpeningDate = openingDate, IsDefault = true },
        new CashAccount { BusinessId = businessId, Name = "Bank", Type = CashAccountType.Bank, OpeningDate = openingDate }
    };

    private static UserBusinessMembership PickMembership(User user, Guid? requested)
    {
        var active = user.Memberships.Where(m => m.IsActive && m.Business.IsActive).ToList();
        if (active.Count == 0) throw new ForbiddenException("This account has no active business membership.");
        if (requested is { } id)
            return active.FirstOrDefault(m => m.BusinessId == id) ?? throw new ForbiddenException("You are not a member of that business.");
        return active.FirstOrDefault(m => m.IsDefault) ?? active[0];
    }

    private Task<AuthResponse> IssueTokensAsync(User user, Business business, UserRole role, Guid familyId, CancellationToken ct, string? deviceId = null)
    {
        var access = _tokens.CreateAccessToken(user, business, role);
        var refresh = _tokens.CreateOpaqueToken();
        var now = _clock.UtcNow;
        var expires = now.Add(_tokens.RefreshTokenLifetime);
        _db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            BusinessId = business.Id,
            TokenHash = _tokens.Hash(refresh),
            FamilyId = familyId,
            DeviceId = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId.Trim()[..Math.Min(deviceId.Trim().Length, 100)],
            ExpiresAtUtc = expires,
            CreatedByIp = _current.IpAddress
        });

        return Task.FromResult(new AuthResponse(
            access.Token,
            access.ExpiresAtUtc,
            (int)Math.Max(0, (access.ExpiresAtUtc - now).TotalSeconds),
            refresh,
            expires,
            new AuthUserDto(user.Id, user.FullName, user.Email, role, business.Id, business.Name)));
    }
}
