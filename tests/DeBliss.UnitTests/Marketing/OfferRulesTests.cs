using DeBliss.Application.Marketing;
using DeBliss.Domain.Marketing;

namespace DeBliss.UnitTests.Marketing;

/// <summary>
/// The offer rules at fixed moments: automatic activation and expiry by date,
/// sold out, pause, and the per-start time rules (weekday, daily window,
/// duration fit, notice, specific dates, manual reservations). Pure — the
/// clock and the salon zone are passed in, so no test waits for real time.
/// </summary>
public sealed class OfferRulesTests
{
    private static readonly TimeZoneInfo Dubai = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dubai");

    /// <summary>Tuesday 8 December 2026, 08:00 salon time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 8, 0, 0, TimeSpan.FromHours(4));

    private static DateTimeOffset Salon(int day, int hour, int minute = 0) =>
        new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(4));

    private static CampaignOffer Offer(Action<CampaignOffer>? configure = null, CampaignPublishState state = CampaignPublishState.Published)
    {
        var campaign = new Campaign
        {
            Name = "December",
            StartsAt = Salon(1, 0),
            EndsAt = Salon(31, 23),
            PublishState = state,
        };
        var offer = new CampaignOffer
        {
            Campaign = campaign,
            Title = "Blowout",
            PromoPrice = 449m,
            OriginalPrice = 650m,
            TotalSlots = 20,
            EligibleDays = OfferWeekdays.Monday | OfferWeekdays.Tuesday | OfferWeekdays.Wednesday | OfferWeekdays.Thursday | OfferWeekdays.Friday,
            WindowStart = new TimeOnly(10, 0),
            WindowEnd = new TimeOnly(17, 0),
        };
        configure?.Invoke(offer);
        return offer;
    }

    [Theory]
    [InlineData(CampaignPublishState.Draft, 15, CampaignStatus.Draft)]
    [InlineData(CampaignPublishState.Published, 0, CampaignStatus.Scheduled)]  // before 1 Dec
    [InlineData(CampaignPublishState.Published, 15, CampaignStatus.Active)]
    [InlineData(CampaignPublishState.Published, 40, CampaignStatus.Expired)]   // after 31 Dec
    [InlineData(CampaignPublishState.Paused, 15, CampaignStatus.Paused)]
    [InlineData(CampaignPublishState.Paused, 40, CampaignStatus.Expired)]
    [InlineData(CampaignPublishState.Archived, 15, CampaignStatus.Archived)]
    public void Campaign_status_follows_the_dates_without_any_job(CampaignPublishState state, int daysFromNovember30, CampaignStatus expected)
    {
        var campaign = new Campaign { StartsAt = Salon(1, 0), EndsAt = Salon(31, 23), PublishState = state };
        var moment = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.FromHours(4)).AddDays(daysFromNovember30);

        Assert.Equal(expected, campaign.StatusAt(moment));
    }

    [Fact]
    public void Offer_state_covers_available_sold_out_expired_paused_and_upcoming()
    {
        Assert.Equal(OfferRules.Available, OfferRules.StateAt(Offer(), Now, booked: 19));
        Assert.Equal(OfferRules.SoldOut, OfferRules.StateAt(Offer(), Now, booked: 20));
        Assert.Equal(OfferRules.Expired, OfferRules.StateAt(Offer(o => o.ValidUntil = Now), Now, booked: 0));
        Assert.Equal(OfferRules.Expired, OfferRules.StateAt(Offer(o => o.BookingClosesAt = Now.AddMinutes(-1)), Now, booked: 0));
        Assert.Equal(OfferRules.Paused, OfferRules.StateAt(Offer(o => o.IsPaused = true), Now, booked: 0));
        Assert.Equal(OfferRules.Paused, OfferRules.StateAt(Offer(state: CampaignPublishState.Paused), Now, booked: 0));
        Assert.Equal(OfferRules.Upcoming, OfferRules.StateAt(Offer(), Salon(1, 0).AddDays(-2), booked: 0));
        // Expired wins over sold out: an ended offer is ended.
        Assert.Equal(OfferRules.Expired, OfferRules.StateAt(Offer(o => o.ValidUntil = Now), Now, booked: 20));
        Assert.Equal(1, OfferRules.Remaining(Offer(), 19));
        Assert.Null(OfferRules.Remaining(Offer(o => o.TotalSlots = null), 5));
    }

    [Fact]
    public void Discount_percent_is_derived_from_the_two_prices()
    {
        Assert.Equal(31, Offer().DiscountPercent);
        Assert.Null(Offer(o => o.OriginalPrice = null).DiscountPercent);
    }

    [Theory]
    [InlineData(8, 10, 0, 120, null)]                                   // Tue 10:00, 2 h, ends 12:00
    [InlineData(8, 15, 0, 120, null)]                                   // ends exactly at 17:00
    [InlineData(8, 15, 30, 120, "past the offer's hours")]             // would end 17:30
    [InlineData(9, 9, 30, 60, "outside the offer's hours")]            // Wed, before 10:00
    [InlineData(12, 10, 0, 60, "day of the week")]                     // Saturday
    [InlineData(8, 8, 30, 60, "too soon")]                             // within the 2 h notice
    public void Start_times_respect_weekday_window_duration_and_notice(int day, int hour, int minute, int duration, string? reason)
    {
        var offer = Offer(o => o.MinimumNoticeMinutes = 120);

        var result = OfferRules.CheckTime(offer, Salon(day, hour, minute), duration, Now, Dubai);

        if (reason is null)
        {
            Assert.Null(result);
        }
        else
        {
            Assert.NotNull(result);
            Assert.Contains(reason, result);
        }
    }

    [Fact]
    public void Specific_dates_and_validity_limit_the_days()
    {
        var datesOnly = Offer(o => o.Dates.Add(new CampaignOfferDate { Date = new DateOnly(2026, 12, 9) }));

        Assert.NotNull(OfferRules.CheckTime(datesOnly, Salon(10, 10), 60, Now, Dubai));
        Assert.Null(OfferRules.CheckTime(datesOnly, Salon(9, 10), 60, Now, Dubai));

        var shortRun = Offer(o => o.ValidUntil = Salon(9, 0));
        Assert.Contains("validity", OfferRules.CheckTime(shortRun, Salon(10, 10), 60, Now, Dubai));
    }

    [Fact]
    public void Manual_offers_accept_only_reserved_starts_and_their_staff()
    {
        var staffA = Guid.NewGuid();
        var staffB = Guid.NewGuid();
        var manual = Offer(o =>
        {
            o.AvailabilityMode = OfferAvailabilityMode.Manual;
            o.ReservedSlots.Add(new CampaignOfferReservedSlot { StartsAt = Salon(9, 11), StaffId = staffA });
        });

        Assert.Null(OfferRules.CheckTime(manual, Salon(9, 11), 60, Now, Dubai));
        Assert.Contains("reserved", OfferRules.CheckTime(manual, Salon(9, 13), 60, Now, Dubai));
        Assert.True(OfferRules.IsStaffAllowed(manual, staffA, Salon(9, 11)));
        Assert.False(OfferRules.IsStaffAllowed(manual, staffB, Salon(9, 11)));
    }

    [Fact]
    public void Eligible_staff_list_narrows_who_may_perform_the_offer()
    {
        var allowed = Guid.NewGuid();
        var offer = Offer(o => o.Staff.Add(new CampaignOfferStaff { StaffId = allowed }));

        Assert.True(OfferRules.IsStaffAllowed(offer, allowed, Salon(9, 11)));
        Assert.False(OfferRules.IsStaffAllowed(offer, Guid.NewGuid(), Salon(9, 11)));
        Assert.True(OfferRules.IsStaffAllowed(Offer(), Guid.NewGuid(), Salon(9, 11)));
    }
}
