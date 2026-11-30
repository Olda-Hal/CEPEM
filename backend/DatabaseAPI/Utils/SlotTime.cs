namespace DatabaseAPI.Utils;

/// <summary>
/// Reservation slot times are persisted in UTC. Values loaded from MySQL have
/// <see cref="DateTimeKind.Unspecified"/>, so every API boundary normalises
/// them to UTC before serialisation; display-only values (e-mails, SMS) are
/// converted to the centre's local time.
/// </summary>
public static class SlotTime
{
    private const string DefaultTimeZoneId = "Europe/Prague";

    private static readonly IReadOnlyDictionary<string, string> ZoneByCountryCode =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["CZ"] = "Europe/Prague",
            ["SK"] = "Europe/Bratislava",
            ["DE"] = "Europe/Berlin",
            ["AT"] = "Europe/Vienna",
            ["PL"] = "Europe/Warsaw",
            ["NL"] = "Europe/Amsterdam"
        };

    /// <summary>
    /// Treats an unspecified value as already-UTC (legacy DB rows and old
    /// clients) and converts an explicit local value.
    /// </summary>
    public static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    public static DateTime? AsUtc(DateTime? value) =>
        value.HasValue ? AsUtc(value.Value) : null;

    public static TimeZoneInfo ResolveZone(string? countryCode)
    {
        var code = string.IsNullOrWhiteSpace(countryCode) ? "CZ" : countryCode.Trim().ToUpperInvariant();
        var timeZoneId = ZoneByCountryCode.TryGetValue(code, out var mapped)
            ? mapped
            : DefaultTimeZoneId;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    /// <summary>UTC instant → wall-clock time at the centre.</summary>
    public static DateTime ToLocal(DateTime utc, string? countryCode) =>
        TimeZoneInfo.ConvertTimeFromUtc(AsUtc(utc), ResolveZone(countryCode));

    /// <summary>Local (unspecified) wall-clock time → UTC.</summary>
    public static DateTime LocalToUtc(DateTime local, string? countryCode)
    {
        var zone = ResolveZone(countryCode);
        var value = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        // Spring-forward DST gaps: nudge forward until the clock exists.
        while (zone.IsInvalidTime(value))
        {
            value = value.AddMinutes(30);
        }

        return TimeZoneInfo.ConvertTimeToUtc(value, zone);
    }

    /// <summary>First instant of a calendar day at the centre, in UTC.</summary>
    public static DateTime LocalDayStartUtc(DateOnly day, string? countryCode) =>
        LocalToUtc(day.ToDateTime(TimeOnly.MinValue), countryCode);

    /// <summary>Exclusive end instant of a calendar day at the centre, in UTC.</summary>
    public static DateTime LocalDayEndUtc(DateOnly day, string? countryCode) =>
        LocalDayStartUtc(day.AddDays(1), countryCode);
}
