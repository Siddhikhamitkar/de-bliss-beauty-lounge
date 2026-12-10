using DeBliss.Application.Common.Exceptions;
using DeBliss.Domain.Marketing;
using DeBliss.Domain.Notifications.Push;
using DeBliss.Domain.Scheduling;
using DeBliss.UnitTests.TestDoubles;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Notifications.Push;

/// <summary>The owner's notifications: validation, audiences, confirmation, scheduling and tests.</summary>
public class PushNotificationServiceTests : IDisposable
{
    private readonly PushHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Appointment_topics_cannot_be_sent_in_bulk()
    {
        var error = await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _h.Notifications.CreateAsync(PushHarness.Draft(topic: "AppointmentReminder"), null));

        Assert.Contains("topic", error.Errors.Keys);
    }

    [Fact]
    public async Task Images_must_be_https()
    {
        var error = await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _h.Notifications.CreateAsync(PushHarness.Draft(imageUrl: "http://example.com/a.jpg"), null));

        Assert.Contains("imageUrl", error.Errors.Keys);
    }

    [Fact]
    public async Task An_offer_link_brings_its_campaign_and_opens_the_exact_offer()
    {
        var campaign = await _h.CampaignAsync();
        var offer = await _h.OfferAsync(campaign);

        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(link: "Offer", offerId: offer), null);

        Assert.Equal(campaign, draft.CampaignId);
        Assert.Equal(offer, draft.LinkTargetId);
        Assert.Equal($"/offer/{offer}", draft.LinkPath);
        Assert.Equal("Draft", draft.Status);
    }

    [Fact]
    public async Task A_campaign_link_needs_a_campaign()
    {
        var error = await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _h.Notifications.CreateAsync(PushHarness.Draft(link: "Campaign"), null));

        Assert.Contains("linkTargetId", error.Errors.Keys);
    }

    [Fact]
    public async Task Marketing_reaches_only_customers_who_opted_in_with_an_active_phone()
    {
        await _h.SubscriberAsync("Opted", promotions: true);
        await _h.SubscriberAsync("NotOpted", promotions: false);
        var (gone, token) = await _h.SubscriberAsync("SignedOut", promotions: true);
        await _h.Customers.UnregisterDeviceAsync(gone, new(token, "SignedOut"));
        await CustomerSeed.CustomerAsync(_h.Context, "NoApp", "Test");

        var audience = await _h.Notifications.PreviewAudienceAsync(new("FlashSale", "AllOptedIn", null, null));

        Assert.Equal(1, audience.Customers);
        Assert.Equal(1, audience.Devices);
    }

    [Fact]
    public async Task Engagement_uses_its_own_preference()
    {
        await _h.SubscriberAsync("PromoOnly", promotions: true, engagement: false);
        await _h.SubscriberAsync("Engaged", promotions: false, engagement: true);

        var audience = await _h.Notifications.PreviewAudienceAsync(new("CustomerReward", "AllOptedIn", null, null));

        Assert.Equal(1, audience.Customers);
    }

    [Fact]
    public async Task Booked_category_audiences_follow_real_bookings()
    {
        var hair = await CatalogueSeed.CategoryAsync(_h.Context, "Hair");
        var nails = await CatalogueSeed.CategoryAsync(_h.Context, "Nails");
        var haircut = await CatalogueSeed.ServiceAsync(_h.Context, hair, "Haircut", 100m);
        var manicure = await CatalogueSeed.ServiceAsync(_h.Context, nails, "Manicure", 80m);
        var (hairClient, _) = await _h.SubscriberAsync("Hair");
        var (nailClient, _) = await _h.SubscriberAsync("Nails");
        var (cancelled, _) = await _h.SubscriberAsync("Cancelled");
        var start = _h.Clock.GetUtcNow().AddDays(-10);
        await CustomerSeed.AppointmentAsync(_h.Context, hairClient, start, lines: [(haircut, null, "Haircut")]);
        await CustomerSeed.AppointmentAsync(_h.Context, nailClient, start, lines: [(manicure, null, "Manicure")]);
        await CustomerSeed.AppointmentAsync(_h.Context, cancelled, start, AppointmentStatus.Cancelled, [(haircut, null, "Haircut")]);

        var audience = await _h.Notifications.PreviewAudienceAsync(new("NewOffer", "BookedCategories", [hair], null));

        Assert.Equal(1, audience.Customers);
    }

    [Fact]
    public async Task Lapsed_birthday_and_never_visited_audiences()
    {
        var now = _h.Clock.GetUtcNow();
        var (lapsed, _) = await _h.SubscriberAsync("Lapsed", engagement: true);
        var (recent, _) = await _h.SubscriberAsync("Recent", engagement: true);
        await _h.SubscriberAsync("Never", engagement: true, birthday: new DateOnly(1990, 10, 20));
        await CustomerSeed.AppointmentAsync(_h.Context, lapsed, now.AddDays(-120));
        await CustomerSeed.AppointmentAsync(_h.Context, recent, now.AddDays(-120));
        await CustomerSeed.AppointmentAsync(_h.Context, recent, now.AddDays(-10));

        var notVisited = await _h.Notifications.PreviewAudienceAsync(new("ReEngagement", "NotVisitedFor", null, 90));
        var birthdays = await _h.Notifications.PreviewAudienceAsync(new("BirthdayOffer", "BirthdayThisMonth", null, null));
        var never = await _h.Notifications.PreviewAudienceAsync(new("Welcome", "NeverVisited", null, null));

        Assert.Equal(1, notVisited.Customers);
        Assert.Equal(1, birthdays.Customers);
        Assert.Equal(1, never.Customers);
    }

    [Fact]
    public async Task Send_now_needs_the_confirmed_count_and_refuses_a_larger_audience()
    {
        await _h.SubscriberAsync("Lina");
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);

        var missing = await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.SendNowAsync(draft.Id, new(null), null));
        Assert.Contains("confirmedDevices", missing.Errors.Keys);

        await _h.SubscriberAsync("Maya");
        var grown = await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.SendNowAsync(draft.Id, new(1), null));
        Assert.Contains("confirmedDevices", grown.Errors.Keys);

        var queued = await _h.Notifications.SendNowAsync(draft.Id, new(2), null);
        Assert.Equal("Scheduled", queued.Status);
        Assert.Empty(_h.Expo.Batches); // nothing is sent by the request itself
    }

    [Fact]
    public async Task Send_now_with_nobody_to_receive_it_is_refused()
    {
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);

        var error = await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.SendNowAsync(draft.Id, new(0), null));

        Assert.Contains("audience", error.Errors.Keys);
    }

    [Fact]
    public async Task A_notification_for_an_unpublished_campaign_cannot_be_sent()
    {
        await _h.SubscriberAsync("Lina");
        var campaign = await _h.CampaignAsync(CampaignPublishState.Draft);
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(link: "Campaign", campaignId: campaign), null);

        var error = await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.SendNowAsync(draft.Id, new(1), null));

        Assert.Contains("campaignId", error.Errors.Keys);
    }

    [Fact]
    public async Task Scheduling_rules_and_unscheduling_back_to_a_draft()
    {
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);
        var now = _h.Clock.GetUtcNow();

        await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.ScheduleAsync(draft.Id, new(now.AddMinutes(1)), null));
        await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.ScheduleAsync(draft.Id, new(now.AddDays(91)), null));

        var scheduled = await _h.Notifications.ScheduleAsync(draft.Id, new(now.AddHours(3)), null);
        Assert.Equal("Scheduled", scheduled.Status);

        // A scheduled notification is locked until it is unscheduled.
        await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.UpdateAsync(draft.Id, PushHarness.Draft(), default));

        var back = await _h.Notifications.UnscheduleAsync(draft.Id);
        Assert.Equal("Draft", back.Status);
        Assert.Null(back.ScheduledFor);
        Assert.Equal("Draft", (await _h.Context.PushNotifications.AsNoTracking().SingleAsync()).Status.ToString());
    }

    [Fact]
    public async Task Only_drafts_can_be_deleted_and_deleted_drafts_disappear()
    {
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);

        await _h.Notifications.DeleteAsync(draft.Id);

        Assert.Empty(await _h.Notifications.ListAsync());
        await Assert.ThrowsAsync<NotFoundException>(() => _h.Notifications.GetAsync(draft.Id));
    }

    [Fact]
    public async Task A_test_goes_only_to_that_accounts_phones_and_leaves_the_draft_alone()
    {
        var (owner, ownerToken) = await _h.SubscriberAsync("Owner", promotions: false, phone: "+971501234567");
        await _h.SubscriberAsync("Customer");
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);

        var result = await _h.Notifications.SendTestAsync(draft.Id, new("+971 50 123 4567"));

        Assert.Equal(1, result.Devices);
        Assert.Equal(1, result.Submitted);
        var message = Assert.Single(_h.Expo.Sent);
        Assert.Equal(ownerToken, message.To);
        Assert.StartsWith("[Test] ", message.Title);
        Assert.Equal("Draft", (await _h.Notifications.GetAsync(draft.Id)).Status);
        Assert.Equal(0, (await _h.Notifications.GetAsync(draft.Id)).Stats.Submitted);
        Assert.True(await _h.Context.PushDeliveries.AllAsync(delivery => delivery.IsTest && delivery.CustomerId == owner));
    }

    [Fact]
    public async Task A_test_to_a_number_without_a_phone_is_refused()
    {
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);

        await Assert.ThrowsAsync<ValidationFailedException>(() => _h.Notifications.SendTestAsync(draft.Id, new("+971509999999")));
        Assert.Empty(_h.Expo.Batches);
    }
}
