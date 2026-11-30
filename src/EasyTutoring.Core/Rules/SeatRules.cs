using EasyTutoring.Core.Entities;

namespace EasyTutoring.Core.Rules;

public static class SeatRules
{
    public static readonly TimeSpan DefaultOfferHold = TimeSpan.FromHours(24);

    /// <summary>Seats held by outstanding waitlist offers are not available to walk-in enrolments.</summary>
    public static int SeatsLeft(int capacity, int activeEnrolments, int outstandingOffers)
        => Math.Max(0, capacity - activeEnrolments - outstandingOffers);

    /// <summary>FIFO: earliest joined first, ties broken by id for determinism.</summary>
    public static WaitlistEntry? NextToOffer(IEnumerable<WaitlistEntry> entries)
        => entries.Where(e => e.Status == WaitlistStatus.Waiting)
                  .OrderBy(e => e.JoinedAt).ThenBy(e => e.Id)
                  .FirstOrDefault();

    public static void MakeOffer(WaitlistEntry entry, DateTimeOffset now, TimeSpan? hold = null)
    {
        entry.Status = WaitlistStatus.Offered;
        entry.OfferedAt = now;
        entry.OfferExpiresAt = now + (hold ?? DefaultOfferHold);
    }

    public static bool IsOfferExpired(WaitlistEntry entry, DateTimeOffset now)
        => entry.Status == WaitlistStatus.Offered && entry.OfferExpiresAt is { } exp && exp <= now;

    public static bool CanAcceptOffer(WaitlistEntry entry, DateTimeOffset now)
        => entry.Status == WaitlistStatus.Offered && !IsOfferExpired(entry, now);
}
