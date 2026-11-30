namespace EasyTutoring.Core.Rules;

/// <summary>Small, pure calculations used on the term report.</summary>
public static class ReportRules
{
    /// <summary>Whole-number percentage of <paramref name="part"/> in <paramref name="total"/>; null when there is nothing to measure.</summary>
    public static int? Percent(int part, int total)
        => total <= 0 ? null : (int)Math.Round(part * 100.0 / total, MidpointRounding.AwayFromZero);

    /// <summary>Percentage a score earned out of the maximum, to one decimal place; null when the maximum is not positive.</summary>
    public static decimal? ScorePercent(decimal score, decimal max)
        => max <= 0 ? null : Math.Round(score * 100m / max, 1, MidpointRounding.AwayFromZero);

    /// <summary>Attendance rate: a late arrival still counts as attending. Only recorded sessions are counted.</summary>
    public static int? AttendanceRate(int present, int late, int absent) => Percent(present + late, present + late + absent);

    /// <summary>Homework rate: late hand-ins count as handed in. Only homework the teacher has marked is counted.</summary>
    public static int? HomeworkRate(int done, int late, int missing) => Percent(done + late, done + late + missing);
}
