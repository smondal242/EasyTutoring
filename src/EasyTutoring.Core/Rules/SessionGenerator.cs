using NodaTime;

namespace EasyTutoring.Core.Rules;

/// <summary>Generates weekly session instants for a class series in the centre's time zone (DST-safe).</summary>
public static class SessionGenerator
{
    public static IReadOnlyList<(DateTimeOffset StartsAt, DateTimeOffset EndsAt)> Generate(
        DayOfWeek dayOfWeek, TimeOnly startTime, int durationMinutes,
        DateOnly startDate, DateOnly endDate, string timeZoneId)
    {
        if (endDate < startDate) throw new ArgumentException("End date must be on or after start date.");
        if (durationMinutes <= 0) throw new ArgumentException("Duration must be positive.");

        var zone = DateTimeZoneProviders.Tzdb[timeZoneId];
        var result = new List<(DateTimeOffset, DateTimeOffset)>();

        var d = startDate;
        while (d.DayOfWeek != dayOfWeek) d = d.AddDays(1);

        for (; d <= endDate; d = d.AddDays(7))
        {
            var local = new LocalDateTime(d.Year, d.Month, d.Day, startTime.Hour, startTime.Minute);
            var start = zone.AtLeniently(local);
            var end = start.Plus(Duration.FromMinutes(durationMinutes));
            result.Add((start.ToDateTimeOffset().ToUniversalTime(), end.ToDateTimeOffset().ToUniversalTime()));
        }
        return result;
    }
}
