using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DeBliss.Application.Identity;
using DeBliss.Application.Marketing.Dtos;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Api;

/// <summary>
/// Offers &amp; campaigns over the real pipeline: owner-only management with
/// publish/overlap rules, the anonymous offers feed, offer availability that
/// layers the offer's weekday/time window, duration fit and eligible staff on
/// the existing availability engine, and offer booking through the existing
/// customer booking endpoint — promo price snapshot, quota counted from real
/// bookings, sold-out and cancellation restore, concurrent last-slot race,
/// pause/expiry, and the front desk editing an offer booking.
/// </summary>
public sealed class CampaignsApiTests : ApiTestBase
{
    private const string Password = "Test#Customer123";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly TimeZoneInfo SalonZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dubai");

    private int _customerSequence;

    public CampaignsApiTests()
    {
        Factory.SeedRoleAsync(RoleNames.Customer).GetAwaiter().GetResult();
    }

    private static DateOnly NextSalon(DayOfWeek day)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SalonZone).DateTime);
        var daysAhead = ((int)day - (int)today.DayOfWeek + 7) % 7;

        return daysAhead == 0 ? today.AddDays(7) : today.AddDays(daysAhead);
    }

    private static DateTimeOffset SalonSlot(DateOnly date, int hour, int minute = 0)
    {
        var local = date.ToDateTime(new TimeOnly(hour, minute));

        return new DateTimeOffset(local, SalonZone.GetUtcOffset(local));
    }

    [Fact]
    public async Task Owner_publishes_a_campaign_and_customers_see_flash_above_monthly_with_live_counts()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("December Glow");
        await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await AddOfferAsync(campaign.Id, MonthlyOffer(arranged.ServiceId, "Gloss Treatment"));

        using var anonymous = AnonymousClient;
        var before = await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"));
        Assert.Null(before.Campaign);

        var published = await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        Assert.Equal("Active", published.Status);

        var live = await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"));

        Assert.NotNull(live.Campaign);
        Assert.Equal("December Glow", live.Campaign!.Name);
        var flash = Assert.Single(live.Campaign.FlashOffers);
        var monthly = Assert.Single(live.Campaign.MonthlyOffers);
        Assert.Equal(449m, flash.PromoPrice);
        Assert.Equal(650m, flash.OriginalPrice);
        Assert.Equal(31, flash.DiscountPercent);
        Assert.Equal(20, flash.TotalSlots);
        Assert.Equal(20, flash.RemainingSlots);
        Assert.Equal("Available", flash.State);
        Assert.Equal(["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"], flash.EligibleDays);
        Assert.Equal("10:00", flash.WindowStart);
        Assert.Null(monthly.TotalSlots);
        Assert.True(monthly.IsBookable);
    }

    [Fact]
    public async Task Campaign_management_is_owner_only()
    {
        using var anonymous = AnonymousClient;

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/campaigns")).StatusCode);

        var (customer, _) = await ActivateCustomerAsync("+971 50 700 9001", Password);
        using (customer)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/campaigns")).StatusCode);
        }
    }

    [Fact]
    public async Task Only_one_campaign_can_be_published_for_overlapping_dates()
    {
        var arranged = await ArrangeAsync();
        var first = await CreateCampaignAsync("December");
        await AddOfferAsync(first.Id, MonthlyOffer(arranged.ServiceId, "A"));
        await PostAsync<CampaignDto>($"/api/campaigns/{first.Id}/publish");

        var second = await CreateCampaignAsync("Overlap");
        await AddOfferAsync(second.Id, MonthlyOffer(arranged.ServiceId, "B"));

        var refused = await Client.PostAsync($"/api/campaigns/{second.Id}/publish", null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        // A later, non-overlapping campaign is scheduled and goes live by itself.
        var january = await CreateCampaignAsync("January", startsAt: DateTimeOffset.UtcNow.AddDays(40), endsAt: DateTimeOffset.UtcNow.AddDays(70));
        await AddOfferAsync(january.Id, MonthlyOffer(arranged.ServiceId, "C"));
        var scheduled = await PostAsync<CampaignDto>($"/api/campaigns/{january.Id}/publish");
        Assert.Equal("Scheduled", scheduled.Status);
    }

    [Fact]
    public async Task Offer_availability_honours_weekdays_hours_and_service_duration()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Window");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { WindowEnd = "14:00", EligibleDays = ["Tuesday"] });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var anonymous = AnonymousClient;

        var tuesday = await ReadAsync<OfferAvailabilityDto>(
            await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));

        // A 120-minute service inside 10:00–14:00: the last start that still
        // finishes in the window is 12:00.
        Assert.Equal(
            [SalonSlot(arranged.Tuesday, 10), SalonSlot(arranged.Tuesday, 10, 30), SalonSlot(arranged.Tuesday, 11), SalonSlot(arranged.Tuesday, 11, 30), SalonSlot(arranged.Tuesday, 12)],
            tuesday.Slots.Select(slot => slot.StartsAt).ToList());

        // Staff work Wednesday too, but the offer is Tuesday-only.
        var wednesday = await ReadAsync<OfferAvailabilityDto>(
            await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday.AddDays(1):yyyy-MM-dd}"));
        Assert.Empty(wednesday.Slots);
    }

    [Fact]
    public async Task Offer_availability_respects_existing_bookings_and_eligible_staff()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Staff");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { WindowEnd = "14:00", StaffIds = [arranged.StaffId] });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        // An ordinary reception booking for the eligible therapist 10:00–12:00.
        var reception = await Client.PostAsJsonAsync("/api/appointments", new
        {
            customerId = (Guid?)null,
            walkInCustomerName = "Walk In",
            startsAt = SalonSlot(arranged.Tuesday, 10),
            services = new[] { new { serviceId = arranged.ServiceId, staffId = arranged.StaffId } },
        });
        reception.EnsureSuccessStatusCode();

        using var anonymous = AnonymousClient;
        var day = await ReadAsync<OfferAvailabilityDto>(
            await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));

        // The second therapist is free all day but not eligible for the offer.
        Assert.Equal([SalonSlot(arranged.Tuesday, 12)], day.Slots.Select(slot => slot.StartsAt).ToList());
        Assert.All(day.Slots, slot => Assert.Equal(arranged.StaffId, Assert.Single(slot.Staff).StaffId));
    }

    [Fact]
    public async Task Booking_an_offer_snapshots_the_promo_price_and_counts_the_slot()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Book");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("offer-a@debliss.test");

        var booked = await PostBookingAsync(customer, new
        {
            serviceId = arranged.ServiceId,
            startsAt = SalonSlot(arranged.Tuesday, 11),
            campaignOfferId = offer.Id,
        }, "offer-a-1");

        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var confirmation = await ReadAsync<Confirmation>(booked);
        Assert.Equal(449m, confirmation.Price);
        Assert.Equal("Brazilian Blowout Flash", confirmation.OfferTitle);

        await using (var db = Factory.Database.CreateContext())
        {
            var appointment = await db.Appointments.Include(row => row.Services).SingleAsync(row => row.Id == confirmation.AppointmentId);
            Assert.Equal(offer.Id, appointment.CampaignOfferId);
            Assert.Equal(449m, appointment.OfferPriceSnapshot);
            Assert.Equal("No refunds.", appointment.OfferTermsSnapshot);
            Assert.Equal(449m, Assert.Single(appointment.Services).UnitPrice);
        }

        // Editing the offer later never changes the confirmed booking.
        await PutOfferAsync(campaign.Id, offer.Id, FlashOffer(arranged.ServiceId) with { PromoPrice = 399m });

        await using (var db = Factory.Database.CreateContext())
        {
            Assert.Equal(449m, (await db.Appointments.SingleAsync(row => row.Id == confirmation.AppointmentId)).OfferPriceSnapshot);
        }

        using var anonymous = AnonymousClient;
        var detail = await ReadAsync<PublicOfferResponse>(await anonymous.GetAsync($"/api/public/offers/{offer.Id}"));
        Assert.Equal(1, detail.Offer.BookedSlots);
        Assert.Equal(19, detail.Offer.RemainingSlots);

        // The customer's own history names the offer.
        var history = await customer.GetStringAsync("/api/customer/appointments");
        Assert.Contains("Brazilian Blowout Flash", history);
    }

    [Fact]
    public async Task Offer_booking_outside_the_window_is_refused_server_side()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Guard");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { WindowEnd = "14:00" });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("guard@debliss.test");

        var tooLate = await PostBookingAsync(customer, new
        {
            serviceId = arranged.ServiceId,
            startsAt = SalonSlot(arranged.Tuesday, 13),
            campaignOfferId = offer.Id,
        }, "guard-1");

        Assert.Equal(HttpStatusCode.BadRequest, tooLate.StatusCode);
        Assert.Contains("offer's hours", await tooLate.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sold_out_blocks_booking_and_cancellation_restores_the_slot()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Quota");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { TotalSlots = 1 });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var first = await RegisterCustomerAsync("quota-a@debliss.test");
        using var second = await RegisterCustomerAsync("quota-b@debliss.test");

        var booked = await PostBookingAsync(first, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "q-1");
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var appointmentId = (await ReadAsync<Confirmation>(booked)).AppointmentId;

        var soldOut = await PostBookingAsync(second, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 13), campaignOfferId = offer.Id }, "q-2");
        Assert.Equal(HttpStatusCode.Conflict, soldOut.StatusCode);

        using var anonymous = AnonymousClient;
        var state = await ReadAsync<PublicOfferResponse>(await anonymous.GetAsync($"/api/public/offers/{offer.Id}"));
        Assert.Equal("SoldOut", state.Offer.State);
        Assert.False(state.Offer.IsBookable);

        var cancel = await Client.PatchAsJsonAsync($"/api/appointments/{appointmentId}/status", new { status = "Cancelled", reason = "Customer request" });
        cancel.EnsureSuccessStatusCode();

        var restored = await ReadAsync<PublicOfferResponse>(await anonymous.GetAsync($"/api/public/offers/{offer.Id}"));
        Assert.Equal(1, restored.Offer.RemainingSlots);

        var retry = await PostBookingAsync(second, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 13), campaignOfferId = offer.Id }, "q-3");
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    [Fact]
    public async Task Two_simultaneous_bookings_for_the_last_slot_produce_exactly_one_booking()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Race");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { TotalSlots = 1 });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var a = await RegisterCustomerAsync("race-a@debliss.test");
        using var b = await RegisterCustomerAsync("race-b@debliss.test");

        // Different therapists and times, so only the offer quota stands between them.
        var responses = await Task.WhenAll(
            PostBookingAsync(a, new { serviceId = arranged.ServiceId, staffId = arranged.StaffId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "race-a"),
            PostBookingAsync(b, new { serviceId = arranged.ServiceId, staffId = arranged.OtherStaffId, startsAt = SalonSlot(arranged.Tuesday, 13), campaignOfferId = offer.Id }, "race-b"));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));

        await using var db = Factory.Database.CreateContext();
        Assert.Equal(1, await db.Appointments.CountAsync(row => row.CampaignOfferId == offer.Id));
    }

    [Fact]
    public async Task Daily_limit_is_enforced()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Daily");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { MaxBookingsPerDay = 1 });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var a = await RegisterCustomerAsync("daily-a@debliss.test");
        using var b = await RegisterCustomerAsync("daily-b@debliss.test");

        (await PostBookingAsync(a, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "d-1")).EnsureSuccessStatusCode();

        var full = await PostBookingAsync(b, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 13), campaignOfferId = offer.Id }, "d-2");
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);

        using var anonymous = AnonymousClient;
        var day = await ReadAsync<OfferAvailabilityDto>(
            await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));
        Assert.Equal(0, day.RemainingToday);
        Assert.Empty(day.Slots);
    }

    [Fact]
    public async Task Paused_campaigns_disappear_and_refuse_bookings()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Pause");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        var paused = await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/pause");
        Assert.Equal("Paused", paused.Status);

        using var anonymous = AnonymousClient;
        Assert.Null((await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"))).Campaign);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/public/offers/{offer.Id}")).StatusCode);

        using var customer = await RegisterCustomerAsync("paused@debliss.test");
        var refused = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "p-1");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        // The owner still previews it exactly as customers would see it.
        var preview = await Client.GetFromJsonAsync<PublicCampaignDto>($"/api/campaigns/{campaign.Id}/preview");
        Assert.Equal("Paused", preview!.Status);
    }

    [Fact]
    public async Task Expired_offers_show_as_expired_and_cannot_be_booked()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Expiry");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { BookingClosesAt = DateTimeOffset.UtcNow.AddMinutes(-1) });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        using var anonymous = AnonymousClient;
        var live = await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"));
        Assert.Equal("Expired", Assert.Single(live.Campaign!.FlashOffers).State);

        using var customer = await RegisterCustomerAsync("expired@debliss.test");
        var refused = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "e-1");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    }

    [Fact]
    public async Task Manual_offers_only_offer_the_reserved_times()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Manual");
        var reserved = SalonSlot(arranged.Tuesday, 15);
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with
        {
            WindowStart = null,
            WindowEnd = null,
            AvailabilityMode = "Manual",
            ReservedSlots = [new ReservedSlotInput(reserved, arranged.StaffId)],
        });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        using var anonymous = AnonymousClient;
        var day = await ReadAsync<OfferAvailabilityDto>(
            await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));
        var slot = Assert.Single(day.Slots);
        Assert.Equal(reserved, slot.StartsAt);
        Assert.Equal(arranged.StaffId, Assert.Single(slot.Staff).StaffId);

        using var customer = await RegisterCustomerAsync("manual@debliss.test");
        var other = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "m-1");
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
    }

    [Fact]
    public async Task Front_desk_edit_keeps_the_offer_price_and_a_booked_offer_cannot_be_removed()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Edit");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("edit@debliss.test");
        var booked = await ReadAsync<Confirmation>(await PostBookingAsync(customer,
            new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "edit-1"));

        await using (var db = Factory.Database.CreateContext())
        {
            var customerId = (await db.Appointments.SingleAsync(row => row.Id == booked.AppointmentId)).CustomerId;
            var edit = await Client.PutAsJsonAsync($"/api/appointments/{booked.AppointmentId}", new
            {
                customerId,
                startsAt = SalonSlot(arranged.Tuesday, 14),
                services = new[] { new { serviceId = arranged.ServiceId, staffId = arranged.OtherStaffId } },
                notes = "Moved by reception",
            });
            edit.EnsureSuccessStatusCode();
        }

        await using (var db = Factory.Database.CreateContext())
        {
            var appointment = await db.Appointments.Include(row => row.Services).SingleAsync(row => row.Id == booked.AppointmentId);
            Assert.Equal(offer.Id, appointment.CampaignOfferId);
            Assert.Equal(449m, Assert.Single(appointment.Services).UnitPrice);
        }

        var remove = await Client.DeleteAsync($"/api/campaigns/{campaign.Id}/offers/{offer.Id}");
        Assert.Equal(HttpStatusCode.Conflict, remove.StatusCode);

        var report = await Client.GetFromJsonAsync<CampaignReportDto>($"/api/campaigns/report?campaignId={campaign.Id}");
        var row = Assert.Single(report!.Offers);
        Assert.Equal(1, row.Booked);
        Assert.Equal(449m, row.BookedRevenue);
    }

    [Fact]
    public async Task Checkout_bills_the_offer_price_and_refuses_a_coupon_on_top()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Checkout");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("checkout@debliss.test");
        var booked = await ReadAsync<Confirmation>(await PostBookingAsync(customer,
            new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "co-1"));

        foreach (var status in new[] { "CheckedIn", "InProgress", "Completed" })
        {
            (await Client.PatchAsJsonAsync($"/api/appointments/{booked.AppointmentId}/status", new { status })).EnsureSuccessStatusCode();
        }

        var started = await Client.PostAsJsonAsync("/api/invoices", new { appointmentId = booked.AppointmentId });
        started.EnsureSuccessStatusCode();
        var invoice = await ReadAsync<InvoiceShape>(started);
        Assert.Equal(449m, invoice.SubTotal);

        var withCoupon = await Client.PostAsJsonAsync($"/api/invoices/{invoice.Id}/checkout-preview", new { couponCode = "WELCOME10" });
        Assert.Equal(HttpStatusCode.BadRequest, withCoupon.StatusCode);
        Assert.Contains("offer price", await withCoupon.Content.ReadAsStringAsync());
    }

    private sealed record InvoiceShape(Guid Id, decimal SubTotal);

    [Fact]
    public async Task Ordinary_customer_booking_is_unchanged()
    {
        var arranged = await ArrangeAsync();
        using var customer = await RegisterCustomerAsync("plain@debliss.test");

        var booked = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10) }, "plain-1");

        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        var confirmation = await ReadAsync<Confirmation>(booked);
        Assert.Equal(650m, confirmation.Price);
        Assert.Null(confirmation.OfferTitle);
    }

    [Fact]
    public async Task Several_flash_offers_show_in_display_order_with_monthly_offers_listed_separately()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("December Mix");
        await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { Title = "Third", DisplayOrder = 3 });
        await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { Title = "First", DisplayOrder = 1 });
        await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { Title = "Second", DisplayOrder = 2, TotalSlots = 5 });
        foreach (var title in new[] { "Gloss", "Trim", "Mask" })
        {
            await AddOfferAsync(campaign.Id, MonthlyOffer(arranged.ServiceId, title));
        }
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        using var anonymous = AnonymousClient;
        var live = (await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"))).Campaign!;

        Assert.Equal(["First", "Second", "Third"], live.FlashOffers.Select(offer => offer.Title).ToList());
        Assert.Equal(3, live.MonthlyOffers.Count);
        Assert.Equal(5, live.FlashOffers[1].RemainingSlots);
        Assert.All(live.MonthlyOffers, offer => Assert.Null(offer.RemainingSlots));
    }

    [Fact]
    public async Task Switching_type_and_hiding_the_flash_section_changes_what_customers_see()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Switch");
        await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await AddOfferAsync(campaign.Id, MonthlyOffer(arranged.ServiceId, "Monthly One"));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        var updated = await Client.PutAsJsonAsync($"/api/campaigns/{campaign.Id}", new SaveCampaignRequest(
            "January Calm", "Monthly", null, null, campaign.StartsAt, campaign.EndsAt, "Festive", false, true, 0));
        updated.EnsureSuccessStatusCode();

        using var anonymous = AnonymousClient;
        var live = (await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"))).Campaign!;

        Assert.Equal("January Calm", live.Name);
        Assert.Equal("Monthly", live.Type);
        Assert.Equal("Festive", live.Theme);
        Assert.Empty(live.FlashOffers);
        Assert.Single(live.MonthlyOffers);
    }

    [Fact]
    public async Task A_scheduled_campaign_is_invisible_and_unbookable_until_it_starts()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Next Month", startsAt: DateTimeOffset.UtcNow.AddDays(10), endsAt: DateTimeOffset.UtcNow.AddDays(40));
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        Assert.Equal("Scheduled", (await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish")).Status);

        using var anonymous = AnonymousClient;
        Assert.Null((await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"))).Campaign);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/public/offers/{offer.Id}")).StatusCode);

        using var customer = await RegisterCustomerAsync("early@debliss.test");
        var early = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "early-1");
        Assert.Equal(HttpStatusCode.NotFound, early.StatusCode);
    }

    [Fact]
    public async Task A_two_hour_treatment_is_never_offered_in_a_one_hour_gap()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Gaps");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { StaffIds = [arranged.StaffId] });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        // Sara is busy 10:00–12:00 and 13:00–15:00, leaving a one-hour gap at 12:00.
        foreach (var hour in new[] { 10, 13 })
        {
            (await Client.PostAsJsonAsync("/api/appointments", new
            {
                walkInCustomerName = "Walk In",
                startsAt = SalonSlot(arranged.Tuesday, hour),
                services = new[] { new { serviceId = arranged.ServiceId, staffId = arranged.StaffId } },
            })).EnsureSuccessStatusCode();
        }

        using var anonymous = AnonymousClient;
        var day = await ReadAsync<OfferAvailabilityDto>(
            await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));

        // Only 15:00 fits a full two hours before the 17:00 window end.
        Assert.Equal([SalonSlot(arranged.Tuesday, 15)], day.Slots.Select(slot => slot.StartsAt).ToList());

        using var customer = await RegisterCustomerAsync("gap@debliss.test");
        var squeezed = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, staffId = arranged.StaffId, startsAt = SalonSlot(arranged.Tuesday, 12), campaignOfferId = offer.Id }, "gap-1");
        Assert.NotEqual(HttpStatusCode.Created, squeezed.StatusCode);
    }

    [Fact]
    public async Task Only_days_the_eligible_therapist_works_are_offered()
    {
        var arranged = await ArrangeAsync();
        var tuesdayOnly = await Factory.SeedStaffAsync("Mina", "Tuesday");
        await Factory.SeedWorkingHoursAsync(tuesdayOnly, DayOfWeek.Tuesday, new TimeSpan(9, 0, 0), new TimeSpan(19, 0, 0));
        await using (var db = Factory.Database.CreateContext())
        {
            db.StaffServices.Add(new DeBliss.Domain.Staffing.StaffService { StaffId = tuesdayOnly, ServiceId = arranged.ServiceId });
            await db.SaveChangesAsync();
        }

        var campaign = await CreateCampaignAsync("Mina");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { StaffIds = [tuesdayOnly] });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var anonymous = AnonymousClient;

        var tuesday = await ReadAsync<OfferAvailabilityDto>(await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));
        var wednesday = await ReadAsync<OfferAvailabilityDto>(await anonymous.GetAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday.AddDays(1):yyyy-MM-dd}"));

        Assert.NotEmpty(tuesday.Slots);
        Assert.All(tuesday.Slots, slot => Assert.Equal(tuesdayOnly, Assert.Single(slot.Staff).StaffId));
        Assert.Empty(wednesday.Slots);
    }

    [Fact]
    public async Task Retrying_an_offer_booking_with_the_same_key_never_takes_a_second_slot()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Replay");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("replay@debliss.test");
        var body = new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id };

        var first = await ReadAsync<Confirmation>(await PostBookingAsync(customer, body, "replay-1"));
        var second = await ReadAsync<Confirmation>(await PostBookingAsync(customer, body, "replay-1"));

        Assert.Equal(first.AppointmentId, second.AppointmentId);
        using var anonymous = AnonymousClient;
        Assert.Equal(1, (await ReadAsync<PublicOfferResponse>(await anonymous.GetAsync($"/api/public/offers/{offer.Id}"))).Offer.BookedSlots);
    }

    [Fact]
    public async Task Admin_validation_refuses_offers_that_could_not_be_honoured()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Validation");
        var stranger = await Factory.SeedStaffAsync("Not", "Qualified");

        async Task<string> RefusedAsync(SaveCampaignOfferRequest request)
        {
            var response = await Client.PostAsJsonAsync($"/api/campaigns/{campaign.Id}/offers", request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }

        Assert.Contains("totalSlots", await RefusedAsync(FlashOffer(arranged.ServiceId) with { TotalSlots = null }));
        Assert.Contains("originalPrice", await RefusedAsync(FlashOffer(arranged.ServiceId) with { PromoPrice = 700m }));
        Assert.Contains("windowEnd", await RefusedAsync(FlashOffer(arranged.ServiceId) with { WindowStart = "15:00", WindowEnd = "11:00" }));
        Assert.Contains("eligibleDays", await RefusedAsync(FlashOffer(arranged.ServiceId) with { EligibleDays = ["Funday"] }));
        Assert.Contains("reservedSlots", await RefusedAsync(FlashOffer(arranged.ServiceId) with { AvailabilityMode = "Manual" }));
        Assert.Contains("imageUrl", await RefusedAsync(FlashOffer(arranged.ServiceId) with { ImageUrl = "http://insecure.example/a.jpg" }));
        Assert.Contains("staffIds", await RefusedAsync(FlashOffer(arranged.ServiceId) with { StaffIds = [stranger] }));

        // Slots cannot be cut below what is already booked.
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { TotalSlots = 2 });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("validation@debliss.test");
        (await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = offer.Id }, "v-1")).EnsureSuccessStatusCode();
        (await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 13), campaignOfferId = offer.Id }, "v-2")).EnsureSuccessStatusCode();
        var lowered = await Client.PutAsJsonAsync($"/api/campaigns/{campaign.Id}/offers/{offer.Id}", FlashOffer(arranged.ServiceId) with { TotalSlots = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, lowered.StatusCode);

        // Publishing an empty campaign, or one that has ended, is refused.
        var empty = await CreateCampaignAsync("Empty", startsAt: DateTimeOffset.UtcNow.AddDays(50), endsAt: DateTimeOffset.UtcNow.AddDays(60));
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync($"/api/campaigns/{empty.Id}/publish", null)).StatusCode);
    }

    [Fact]
    public async Task An_individually_paused_offer_is_hidden_and_refused_while_the_rest_stay_live()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Partial");
        var paused = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { Title = "Paused One", IsPaused = true });
        await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId) with { Title = "Live One" });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");

        using var anonymous = AnonymousClient;
        var live = (await ReadAsync<ActiveCampaignResponse>(await anonymous.GetAsync("/api/public/campaigns/active"))).Campaign!;
        Assert.Equal(["Live One"], live.FlashOffers.Select(offer => offer.Title).ToList());

        using var customer = await RegisterCustomerAsync("paused-one@debliss.test");
        var refused = await PostBookingAsync(customer, new { serviceId = arranged.ServiceId, startsAt = SalonSlot(arranged.Tuesday, 10), campaignOfferId = paused.Id }, "po-1");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    }

    [Fact]
    public async Task An_offer_can_sell_a_service_that_is_not_normally_bookable_online()
    {
        var staffId = await Factory.SeedStaffAsync("Rana", "Colour");
        var categoryId = await Factory.SeedCategoryAsync("Colour");
        var serviceId = await Factory.SeedServiceAsync(categoryId, "Balayage", 900m, 60, staffIds: [staffId], isOnlineBookable: false);
        var tuesday = NextSalon(DayOfWeek.Tuesday);
        await Factory.SeedWorkingHoursAsync(staffId, DayOfWeek.Tuesday, new TimeSpan(9, 0, 0), new TimeSpan(19, 0, 0));
        var campaign = await CreateCampaignAsync("Balayage");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(serviceId) with { OriginalPrice = 900m, PromoPrice = 699m });
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var customer = await RegisterCustomerAsync("balayage@debliss.test");

        var plain = await PostBookingAsync(customer, new { serviceId, startsAt = SalonSlot(tuesday, 10) }, "b-1");
        Assert.Equal(HttpStatusCode.BadRequest, plain.StatusCode);

        var viaOffer = await PostBookingAsync(customer, new { serviceId, startsAt = SalonSlot(tuesday, 10), campaignOfferId = offer.Id }, "b-2");
        Assert.Equal(HttpStatusCode.Created, viaOffer.StatusCode);
        Assert.Equal(699m, (await ReadAsync<Confirmation>(viaOffer)).Price);
    }

    /// <summary>
    /// The website and the app bind to the TypeScript contracts in
    /// packages/api-contracts. If the wire shape drifts from them, both
    /// clients break together — this pins the exact property names.
    /// </summary>
    [Fact]
    public async Task The_public_wire_shape_matches_the_shared_client_contracts()
    {
        var arranged = await ArrangeAsync();
        var campaign = await CreateCampaignAsync("Contract");
        var offer = await AddOfferAsync(campaign.Id, FlashOffer(arranged.ServiceId));
        await PostAsync<CampaignDto>($"/api/campaigns/{campaign.Id}/publish");
        using var anonymous = AnonymousClient;

        using var active = JsonDocument.Parse(await anonymous.GetStringAsync("/api/public/campaigns/active"));
        Assert.Equal(["campaign", "serverTime"], Keys(active.RootElement));
        var campaignJson = active.RootElement.GetProperty("campaign");
        Assert.Equal(
            ["bannerImageUrl", "description", "endsAt", "flashOffers", "id", "monthlyOffers", "name", "showFlashSection", "showMonthlySection", "startsAt", "status", "theme", "type"],
            Keys(campaignJson));
        Assert.Equal(
            ["bookedSlots", "bookingClosesAt", "categoryName", "dates", "description", "discountPercent", "durationMinutes", "eligibleDays", "id", "imageUrl", "isBookable", "originalPrice", "promoPrice", "remainingSlots", "section", "serviceId", "serviceName", "state", "terms", "title", "totalSlots", "validFrom", "validUntil", "windowEnd", "windowStart"],
            Keys(campaignJson.GetProperty("flashOffers")[0]));

        using var day = JsonDocument.Parse(await anonymous.GetStringAsync($"/api/public/offers/{offer.Id}/availability?date={arranged.Tuesday:yyyy-MM-dd}"));
        Assert.Equal(["date", "offerId", "remainingSlots", "remainingToday", "slots", "state"], Keys(day.RootElement));
        Assert.Equal(["endsAt", "staff", "startsAt"], Keys(day.RootElement.GetProperty("slots")[0]));

        using var detail = JsonDocument.Parse(await anonymous.GetStringAsync($"/api/public/offers/{offer.Id}"));
        Assert.Equal(["campaignId", "campaignName", "offer", "serverTime"], Keys(detail.RootElement));
    }

    private static List<string> Keys(JsonElement element) =>
        [.. element.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)];

    // ---- arrangement -------------------------------------------------------

    private sealed record Arranged(Guid StaffId, Guid OtherStaffId, Guid ServiceId, DateOnly Tuesday);

    private async Task<Arranged> ArrangeAsync()
    {
        var staffId = await Factory.SeedStaffAsync("Sara", "Stylist");
        var otherId = await Factory.SeedStaffAsync("Lina", "Colour");
        var categoryId = await Factory.SeedCategoryAsync("Hair");
        var serviceId = await Factory.SeedServiceAsync(categoryId, "Brazilian Blowout", 650m, 120, staffIds: [staffId, otherId], isOnlineBookable: true);

        foreach (var member in new[] { staffId, otherId })
        {
            await Factory.SeedWorkingHoursAsync(member, DayOfWeek.Tuesday, new TimeSpan(9, 0, 0), new TimeSpan(19, 0, 0));
            await Factory.SeedWorkingHoursAsync(member, DayOfWeek.Wednesday, new TimeSpan(9, 0, 0), new TimeSpan(19, 0, 0));
        }

        return new Arranged(staffId, otherId, serviceId, NextSalon(DayOfWeek.Tuesday));
    }

    private static SaveCampaignOfferRequest FlashOffer(Guid serviceId) => new(
        Section: "Flash",
        ServiceId: serviceId,
        Title: "Brazilian Blowout Flash",
        Description: "Silky, frizz-free hair.",
        ImageUrl: "https://example.blob.core.windows.net/website-images/offers/blowout.jpg",
        OriginalPrice: 650m,
        PromoPrice: 449m,
        ValidFrom: null,
        ValidUntil: null,
        BookingClosesAt: null,
        TotalSlots: 20,
        MaxBookingsPerDay: null,
        EligibleDays: ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"],
        WindowStart: "10:00",
        WindowEnd: "17:00",
        MinimumNoticeMinutes: 60,
        AvailabilityMode: "Automatic",
        Terms: "No refunds.",
        DisplayOrder: 0,
        IsPaused: false,
        StaffIds: null,
        Dates: null,
        ReservedSlots: null);

    private static SaveCampaignOfferRequest MonthlyOffer(Guid serviceId, string title) => FlashOffer(serviceId) with
    {
        Section = "Monthly",
        Title = title,
        TotalSlots = null,
        WindowStart = null,
        WindowEnd = null,
        EligibleDays = null,
    };

    private async Task<CampaignDto> CreateCampaignAsync(string name, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null)
    {
        var response = await Client.PostAsJsonAsync("/api/campaigns", new SaveCampaignRequest(
            name,
            "Flash",
            "Seasonal treats.",
            null,
            startsAt ?? DateTimeOffset.UtcNow.AddHours(-1),
            endsAt ?? DateTimeOffset.UtcNow.AddDays(30),
            "Signature",
            true,
            true,
            0));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return await ReadAsync<CampaignDto>(response);
    }

    private async Task<CampaignOfferDto> AddOfferAsync(Guid campaignId, SaveCampaignOfferRequest request)
    {
        var response = await Client.PostAsJsonAsync($"/api/campaigns/{campaignId}/offers", request);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Add offer returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        var campaign = await ReadAsync<CampaignDto>(response);

        return campaign.Offers.Single(offer => offer.Title == request.Title);
    }

    private async Task PutOfferAsync(Guid campaignId, Guid offerId, SaveCampaignOfferRequest request)
    {
        var response = await Client.PutAsJsonAsync($"/api/campaigns/{campaignId}/offers/{offerId}", request);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Update offer returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }
    }

    private async Task<T> PostAsync<T>(string path)
    {
        var response = await Client.PostAsync(path, null);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{path} returned {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        return await ReadAsync<T>(response);
    }

    private async Task<HttpClient> RegisterCustomerAsync(string email)
    {
        var phone = $"+971 50 700 {++_customerSequence:0000}";
        var (activated, _) = await ActivateCustomerAsync(phone, Password, email);
        activated.Dispose();

        var client = AnonymousClient;
        await AuthenticateAsync(client, email, Password);

        return client;
    }

    private static Task<HttpResponseMessage> PostBookingAsync<T>(HttpClient client, T body, string idempotencyKey)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/customer/appointments")
        {
            Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json"),
        };

        message.Headers.Add("Idempotency-Key", idempotencyKey);

        return client.SendAsync(message);
    }

    private sealed record Confirmation(Guid AppointmentId, decimal Price, string? OfferTitle);
}
