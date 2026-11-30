namespace EasyTutoring.Core.Rules;

/// <summary>When two weekly classes cannot share one room.</summary>
public static class RoomRules
{
    private const int MinutesPerDay = 24 * 60;
    private const int MinutesPerWeek = 7 * MinutesPerDay;

    /// <summary>
    /// True when both classes would be in the room at the same time on some date: their date ranges overlap, and their
    /// weekly time slots overlap (back-to-back lessons are fine). A late slot that runs past midnight spills into the next day.
    /// </summary>
    public static bool Clashes(DayOfWeek dayA, TimeOnly startA, int minutesA, DateOnly fromA, DateOnly toA,
                               DayOfWeek dayB, TimeOnly startB, int minutesB, DateOnly fromB, DateOnly toB)
    {
        if (fromA > toB || fromB > toA) return false;
        var a = Minute(dayA, startA);
        var b = Minute(dayB, startB);
        // Compare within one week and across the week boundary (Sunday night into Monday).
        foreach (var shift in new[] { -MinutesPerWeek, 0, MinutesPerWeek })
            if (a < b + shift + minutesB && b + shift < a + minutesA) return true;
        return false;
    }

    private static int Minute(DayOfWeek day, TimeOnly start) => (int)day * MinutesPerDay + start.Hour * 60 + start.Minute;
}
