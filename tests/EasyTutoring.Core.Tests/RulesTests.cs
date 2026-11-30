using EasyTutoring.Core.Entities;
using EasyTutoring.Core.Rules;

namespace EasyTutoring.Core.Tests;

public class SessionGeneratorTests
{
    private const string Sydney = "Australia/Sydney";

    [Fact]
    public void Generates_one_session_per_week_on_the_right_weekday()
    {
        // Mon 2027-02-01 .. Sun 2027-04-11 => Tuesdays from 2 Feb
        var sessions = SessionGenerator.Generate(DayOfWeek.Tuesday, new TimeOnly(16, 0), 60,
            new DateOnly(2027, 2, 1), new DateOnly(2027, 4, 11), Sydney);

        Assert.Equal(10, sessions.Count);
        Assert.All(sessions, s => Assert.Equal(TimeSpan.FromMinutes(60), s.EndsAt - s.StartsAt));
        var local = TimeZoneInfo.ConvertTime(sessions[0].StartsAt, TimeZoneInfo.FindSystemTimeZoneById(Sydney));
        Assert.Equal(DayOfWeek.Tuesday, local.DayOfWeek);
        Assert.Equal(16, local.Hour);
    }

    [Fact]
    public void Local_start_time_is_stable_across_the_April_DST_change()
    {
        // Sydney DST ends Sunday 4 April 2027 (UTC+11 -> UTC+10). A 4pm class must stay at 4pm local.
        var sessions = SessionGenerator.Generate(DayOfWeek.Wednesday, new TimeOnly(16, 0), 60,
            new DateOnly(2027, 3, 29), new DateOnly(2027, 4, 14), Sydney);

        var before = sessions.First(s => s.StartsAt < new DateTimeOffset(2027, 4, 3, 0, 0, 0, TimeSpan.Zero));
        var after = sessions.First(s => s.StartsAt > new DateTimeOffset(2027, 4, 5, 0, 0, 0, TimeSpan.Zero));
        Assert.Equal(new TimeSpan(5, 0, 0), before.StartsAt.TimeOfDay);   // 16:00 +11 = 05:00 UTC
        Assert.Equal(new TimeSpan(6, 0, 0), after.StartsAt.TimeOfDay);    // 16:00 +10 = 06:00 UTC
    }

    [Fact]
    public void Rejects_bad_ranges()
    {
        Assert.Throws<ArgumentException>(() => SessionGenerator.Generate(DayOfWeek.Monday, new TimeOnly(9, 0), 60,
            new DateOnly(2027, 2, 10), new DateOnly(2027, 2, 1), Sydney));
        Assert.Throws<ArgumentException>(() => SessionGenerator.Generate(DayOfWeek.Monday, new TimeOnly(9, 0), 0,
            new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 10), Sydney));
    }

    [Fact]
    public void Range_with_no_matching_weekday_returns_empty()
    {
        var sessions = SessionGenerator.Generate(DayOfWeek.Friday, new TimeOnly(9, 0), 60,
            new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 3), Sydney);   // Mon-Wed
        Assert.Empty(sessions);
    }
}

public class SeatRulesTests
{
    private static readonly DateTimeOffset T0 = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(10, 4, 0, 6)]
    [InlineData(10, 10, 0, 0)]
    [InlineData(10, 9, 1, 0)]    // a held offer takes the last seat
    [InlineData(2, 5, 3, 0)]     // never negative
    public void Seats_left_accounts_for_held_offers(int cap, int enrolled, int offers, int expected)
        => Assert.Equal(expected, SeatRules.SeatsLeft(cap, enrolled, offers));

    [Fact]
    public void Next_to_offer_is_first_in_first_out_and_skips_non_waiting()
    {
        var a = new WaitlistEntry { JoinedAt = T0.AddMinutes(5) };
        var b = new WaitlistEntry { JoinedAt = T0.AddMinutes(1) };
        var c = new WaitlistEntry { JoinedAt = T0, Status = WaitlistStatus.Removed };
        Assert.Same(b, SeatRules.NextToOffer([a, b, c]));
        Assert.Null(SeatRules.NextToOffer([c]));
    }

    [Fact]
    public void Offer_lifecycle_expires_after_the_hold()
    {
        var e = new WaitlistEntry { JoinedAt = T0 };
        SeatRules.MakeOffer(e, T0, TimeSpan.FromHours(24));

        Assert.Equal(WaitlistStatus.Offered, e.Status);
        Assert.True(SeatRules.CanAcceptOffer(e, T0.AddHours(23)));
        Assert.False(SeatRules.IsOfferExpired(e, T0.AddHours(23)));
        Assert.True(SeatRules.IsOfferExpired(e, T0.AddHours(24)));
        Assert.False(SeatRules.CanAcceptOffer(e, T0.AddHours(25)));
    }

    [Fact]
    public void Waiting_entries_are_never_expired_or_acceptable()
    {
        var e = new WaitlistEntry();
        Assert.False(SeatRules.IsOfferExpired(e, T0));
        Assert.False(SeatRules.CanAcceptOffer(e, T0));
    }
}

public class ReportRulesTests
{
    [Fact]
    public void Percent_rounds_to_whole_numbers_and_is_null_with_nothing_to_measure()
    {
        Assert.Equal(67, ReportRules.Percent(2, 3));
        Assert.Equal(100, ReportRules.Percent(5, 5));
        Assert.Equal(0, ReportRules.Percent(0, 4));
        Assert.Null(ReportRules.Percent(0, 0));
    }

    [Fact]
    public void Late_arrivals_and_late_hand_ins_still_count_as_attending_and_handed_in()
    {
        Assert.Equal(75, ReportRules.AttendanceRate(present: 2, late: 1, absent: 1));
        Assert.Equal(80, ReportRules.HomeworkRate(done: 3, late: 1, missing: 1));
        Assert.Null(ReportRules.AttendanceRate(0, 0, 0));
        Assert.Null(ReportRules.HomeworkRate(0, 0, 0));
    }

    [Fact]
    public void Score_percent_is_to_one_decimal_place_and_needs_a_positive_maximum()
    {
        Assert.Equal(66.7m, ReportRules.ScorePercent(10, 15));
        Assert.Equal(90m, ReportRules.ScorePercent(18, 20));
        Assert.Null(ReportRules.ScorePercent(5, 0));
    }
}

public class RoomRulesTests
{
    private static readonly DateOnly From = new(2027, 2, 1), To = new(2027, 4, 30);

    private static bool Clash(DayOfWeek d1, int h1, int m1, DayOfWeek d2, int h2, int m2,
        DateOnly? from2 = null, DateOnly? to2 = null)
        => RoomRules.Clashes(d1, new TimeOnly(h1, 0), m1, From, To, d2, new TimeOnly(h2, 0), m2, from2 ?? From, to2 ?? To);

    [Fact]
    public void Overlapping_slots_on_the_same_day_clash()
    {
        Assert.True(Clash(DayOfWeek.Tuesday, 16, 60, DayOfWeek.Tuesday, 16, 30));
        Assert.True(Clash(DayOfWeek.Tuesday, 16, 90, DayOfWeek.Tuesday, 17, 60));
    }

    [Fact]
    public void Back_to_back_and_different_days_do_not_clash()
    {
        Assert.False(Clash(DayOfWeek.Tuesday, 16, 60, DayOfWeek.Tuesday, 17, 60));
        Assert.False(Clash(DayOfWeek.Tuesday, 17, 60, DayOfWeek.Tuesday, 16, 60));
        Assert.False(Clash(DayOfWeek.Tuesday, 16, 60, DayOfWeek.Wednesday, 16, 60));
    }

    [Fact]
    public void Classes_in_different_terms_do_not_clash_even_at_the_same_time()
    {
        Assert.False(Clash(DayOfWeek.Tuesday, 16, 60, DayOfWeek.Tuesday, 16, 60, new DateOnly(2027, 5, 1), new DateOnly(2027, 7, 1)));
        Assert.True(Clash(DayOfWeek.Tuesday, 16, 60, DayOfWeek.Tuesday, 16, 60, new DateOnly(2027, 4, 30), new DateOnly(2027, 7, 1)));   // share the last day
    }

    [Fact]
    public void A_late_class_that_runs_past_midnight_clashes_with_the_early_morning_after()
    {
        Assert.True(RoomRules.Clashes(DayOfWeek.Saturday, new TimeOnly(23, 0), 120, From, To, DayOfWeek.Sunday, new TimeOnly(0, 30), 60, From, To));
        Assert.True(RoomRules.Clashes(DayOfWeek.Sunday, new TimeOnly(23, 0), 120, From, To, DayOfWeek.Monday, new TimeOnly(0, 30), 60, From, To));   // wraps the week
        Assert.False(RoomRules.Clashes(DayOfWeek.Saturday, new TimeOnly(23, 0), 60, From, To, DayOfWeek.Sunday, new TimeOnly(0, 0), 60, From, To));
    }
}
