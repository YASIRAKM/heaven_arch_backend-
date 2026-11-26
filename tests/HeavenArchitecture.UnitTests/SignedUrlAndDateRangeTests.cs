using System.Text;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Exceptions;
using HeavenArchitecture.Infrastructure.Storage;

namespace HeavenArchitecture.UnitTests;

public class SignedUrlAndDateRangeTests
{
    private sealed class FakeClock : IClock
    {
        public DateTime UtcNow { get; set; } = new(2026, 10, 19, 10, 0, 0, DateTimeKind.Utc);
    }

    private static readonly byte[] Key = Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef-unit-test-key");

    [Fact]
    public void Signed_token_round_trips_and_expires()
    {
        var clock = new FakeClock();
        var svc = new HmacSignedUrlService(Key, clock);
        var token = svc.Sign(new Dictionary<string, string> { ["att"] = "abc", ["bid"] = "xyz" }, TimeSpan.FromMinutes(5));

        var payload = svc.Verify(token);
        payload.Should().NotBeNull();
        payload!["att"].Should().Be("abc");
        payload.Should().NotContainKey("exp");

        clock.UtcNow = clock.UtcNow.AddMinutes(6);
        svc.Verify(token).Should().BeNull();
    }

    [Fact]
    public void Tampered_token_is_rejected()
    {
        var svc = new HmacSignedUrlService(Key, new FakeClock());
        var token = svc.Sign(new Dictionary<string, string> { ["bid"] = "1" }, TimeSpan.FromMinutes(5));
        var parts = token.Split('.');
        var tampered = parts[0] + "x." + parts[1];
        svc.Verify(tampered).Should().BeNull();
        svc.Verify("garbage").Should().BeNull();
        new HmacSignedUrlService(Encoding.UTF8.GetBytes("another-key-that-is-long-enough-123456"), new FakeClock()).Verify(token).Should().BeNull();
    }

    [Fact]
    public void DateRange_defaults_to_current_month()
    {
        var today = new DateOnly(2026, 10, 19);
        var r = DateRange.Resolve(null, null, today);
        r.From.Should().Be(new DateOnly(2026, 10, 1));
        r.To.Should().Be(today);
    }

    [Fact]
    public void DateRange_rejects_inverted_range()
    {
        var act = () => DateRange.Resolve(new DateOnly(2026, 10, 20), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 19));
        act.Should().Throw<ValidationException>();
    }

    [Fact]
    public void Paging_clamps_values()
    {
        var p = new PagingQuery { Page = 0, PageSize = 10_000 };
        p.Page.Should().Be(1);
        p.PageSize.Should().Be(PagingQuery.MaxPageSize);
        new PagedResult<int>(new[] { 1 }, 1, 25, 51).TotalPages.Should().Be(3);
    }
}
