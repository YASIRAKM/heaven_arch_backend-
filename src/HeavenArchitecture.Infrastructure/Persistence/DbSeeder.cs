using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HeavenArchitecture.Infrastructure.Persistence;

public sealed class SeedOptions
{
    public bool Enabled { get; set; }
    public string BusinessName { get; set; } = "Heaven Architecture";
    public string OwnerEmail { get; set; } = "owner@heavenarchitecture.local";
    public string OwnerName { get; set; } = "Heaven Architecture Owner";
    public string OwnerPassword { get; set; } = "Owner@12345";
    public string Currency { get; set; } = "INR";
    public string TimeZoneId { get; set; } = "Asia/Kolkata";
}

/// <summary>Creates the first business and owner account for local development.</summary>
public sealed class DbSeeder
{
    private readonly AppDbContext _db;
    private readonly IPasswordService _passwords;
    private readonly ILogger<DbSeeder> _log;

    public DbSeeder(AppDbContext db, IPasswordService passwords, ILogger<DbSeeder> log)
    {
        _db = db;
        _passwords = passwords;
        _log = log;
    }

    public async Task SeedAsync(SeedOptions options, CancellationToken ct = default)
    {
        var email = options.OwnerEmail.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
        {
            _log.LogInformation("Seed skipped: owner {Email} already exists.", email);
            return;
        }

        var user = new User
        {
            Email = email,
            FullName = options.OwnerName,
            PasswordHash = _passwords.Hash(options.OwnerPassword),
            IsActive = true
        };
        var business = new Business
        {
            Name = options.BusinessName,
            Currency = options.Currency,
            TimeZoneId = options.TimeZoneId,
            Email = email
        };
        _db.Users.Add(user);
        _db.Businesses.Add(business);
        user.EmailConfirmed = true;
        _db.Memberships.Add(new UserBusinessMembership { User = user, Business = business, Role = UserRole.Owner, IsDefault = true });
        foreach (var account in Application.Features.Auth.AuthService.DefaultCashAccounts(business.Id, DateOnly.FromDateTime(DateTime.UtcNow)))
            _db.CashAccounts.Add(account);
        await _db.SaveChangesAsync(ct);
        _log.LogInformation("Seeded business '{Business}' with owner {Email}.", business.Name, email);
    }
}
