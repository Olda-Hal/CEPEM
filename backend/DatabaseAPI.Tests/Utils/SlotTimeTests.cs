using DatabaseAPI.Utils;
using Xunit;

namespace DatabaseAPI.Tests.Utils;

public class SlotTimeTests
{
    [Fact]
    public void AsUtc_TreatsUnspecifiedAsUtc()
    {
        var value = new DateTime(2026, 11, 30, 7, 0, 0, DateTimeKind.Unspecified);

        var result = SlotTime.AsUtc(value);

        Assert.Equal(DateTimeKind.Utc, result.Kind);
        Assert.Equal(value.Ticks, result.Ticks);
    }

    [Theory]
    [InlineData(2026, 1, 15, 2026, 1, 14, 23)] // CET (+1)
    [InlineData(2026, 7, 15, 2026, 7, 14, 22)] // CEST (+2)
    public void LocalDayStartUtc_ResolvesPragueMidnight(
        int year, int month, int day,
        int expectedYear, int expectedMonth, int expectedDay, int expectedHour)
    {
        var result = SlotTime.LocalDayStartUtc(new DateOnly(year, month, day), "CZ");

        Assert.Equal(
            new DateTime(expectedYear, expectedMonth, expectedDay, expectedHour, 0, 0, DateTimeKind.Utc),
            result);
    }

    [Fact]
    public void LocalDayEndUtc_DstTransitionDayIsTwentyThreeHours()
    {
        // 2026-03-29 is the spring-forward Sunday in the EU.
        var start = SlotTime.LocalDayStartUtc(new DateOnly(2026, 3, 29), "CZ");
        var end = SlotTime.LocalDayEndUtc(new DateOnly(2026, 3, 29), "CZ");

        Assert.Equal(new DateTime(2026, 3, 28, 23, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(2026, 3, 29, 22, 0, 0, DateTimeKind.Utc), end);
        Assert.Equal(TimeSpan.FromHours(23), end - start);
    }

    [Fact]
    public void LocalToUtc_NudgesInvalidDstGapTimeForward()
    {
        // 02:30 does not exist on 2026-03-29 in Prague; the first valid
        // wall-clock instant after the gap is 03:00 CEST = 01:00 UTC.
        var result = SlotTime.LocalToUtc(new DateTime(2026, 3, 29, 2, 30, 0), "CZ");

        Assert.Equal(new DateTime(2026, 3, 29, 1, 0, 0, DateTimeKind.Utc), result);
    }

    [Fact]
    public void ToLocal_RoundTripsWallClockTime()
    {
        var utc = new DateTime(2026, 7, 15, 6, 0, 0, DateTimeKind.Utc);

        var local = SlotTime.ToLocal(utc, "CZ");

        Assert.Equal(new DateTime(2026, 7, 15, 8, 0, 0), local);
        Assert.Equal(utc, SlotTime.LocalToUtc(local, "CZ"));
    }

    [Fact]
    public void ResolveZone_NlUsesAmsterdam()
    {
        var zone = SlotTime.ResolveZone("NL");

        Assert.Equal("Europe/Amsterdam", zone.Id);
    }
}
