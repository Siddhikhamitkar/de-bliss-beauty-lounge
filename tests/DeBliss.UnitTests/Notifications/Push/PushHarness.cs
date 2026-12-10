using DeBliss.Application.Notifications;
using DeBliss.Application.Notifications.Push;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Domain.Marketing;
using DeBliss.Domain.Notifications.Push;
using DeBliss.Infrastructure.Persistence;
using DeBliss.Infrastructure.Persistence.Repositories;
using DeBliss.UnitTests.TestDoubles;
using Microsoft.Extensions.Logging.Abstractions;

namespace DeBliss.UnitTests.Notifications.Push;

/// <summary>Records what would go to Expo and answers from a script, one result per call.</summary>
internal sealed class FakeExpoPushClient : IExpoPushClient
{
    private int _ticket;

    public List<IReadOnlyList<ExpoPushMessage>> Batches { get; } = [];
    public Queue<Func<IReadOnlyList<ExpoPushMessage>, ExpoSendResult>> Script { get; } = new();
    public Dictionary<string, ExpoReceipt> Receipts { get; } = [];
    public List<IReadOnlyList<string>> ReceiptRequests { get; } = [];

    public IEnumerable<ExpoPushMessage> Sent => Batches.SelectMany(batch => batch);

    public Task<ExpoSendResult> SendAsync(IReadOnlyList<ExpoPushMessage> messages, CancellationToken ct = default)
    {
        Batches.Add(messages);
        var result = Script.Count > 0
            ? Script.Dequeue()(messages)
            : ExpoSendResult.FromTickets(messages.Select(_ => new ExpoTicket(true, $"ticket-{++_ticket}", null, null)).ToList());
        return Task.FromResult(result);
    }

    public Task<IReadOnlyDictionary<string, ExpoReceipt>> GetReceiptsAsync(IReadOnlyList<string> ticketIds, CancellationToken ct = default)
    {
        ReceiptRequests.Add(ticketIds);
        IReadOnlyDictionary<string, ExpoReceipt> found = ticketIds
            .Where(Receipts.ContainsKey)
            .ToDictionary(id => id, id => Receipts[id]);
        return Task.FromResult(found);
    }
}

/// <summary>A SQLite database with the push services wired as in the API (salon at UTC+4).</summary>
internal sealed class PushHarness : IDisposable
{
    public static readonly TimeZoneInfo SalonZone =
        TimeZoneInfo.CreateCustomTimeZone("Salon", TimeSpan.FromHours(4), "Salon", "Salon");

    private int _tokenCounter;

    public PushHarness(PushOptions? options = null)
    {
        Options = options ?? new PushOptions { DispatchEnabled = true };
        Context = Database.CreateContext();
        Repository = new PushRepository(Context, new FixedSalonTimeZone(SalonZone));
        Customers = new CustomerPushService(Repository, Context, Options, Database.Clock);
        Notifications = new PushNotificationService(Repository, Expo, Context, Options, Database.Clock);
        Dispatcher = NewDispatcher("worker-a");
    }

    public SqliteTestDatabase Database { get; } = new();
    public DeBlissDbContext Context { get; }
    public PushOptions Options { get; }
    public FakeExpoPushClient Expo { get; } = new();
    public PushRepository Repository { get; }
    public CustomerPushService Customers { get; }
    public PushNotificationService Notifications { get; }
    public PushDispatchService Dispatcher { get; }
    public FakeTimeProvider Clock => Database.Clock;

    public PushDispatchService NewDispatcher(string workerId) =>
        new(Repository, Expo, Context, new ReminderWorkerIdentity(workerId), Options, Database.Clock,
            NullLogger<PushDispatchService>.Instance);

    public string NewToken() => $"ExponentPushToken[device{++_tokenCounter:D6}abcdef]";

    /// <summary>A signed-up customer with one registered phone and the given preferences.</summary>
    public async Task<(Guid CustomerId, string Token)> SubscriberAsync(
        string firstName,
        bool promotions = true,
        bool engagement = false,
        bool appointments = true,
        DateOnly? birthday = null,
        string? phone = null)
    {
        var customerId = await CustomerSeed.CustomerAsync(Context, firstName, "Test", phoneNumber: phone, dateOfBirth: birthday);
        if (phone is not null)
        {
            var customer = await Context.Customers.FindAsync(customerId);
            customer!.NormalizedPhoneNumber = DeBliss.Domain.Customers.MobileNumber.Normalize(phone);
            await Context.SaveChangesAsync();
        }

        var token = NewToken();
        await Customers.RegisterDeviceAsync(customerId, new(token, "ios", null, "1.0.0"));
        await Customers.UpdatePreferencesAsync(customerId, new(promotions, appointments, engagement));
        return (customerId, token);
    }

    public async Task<Guid> CampaignAsync(CampaignPublishState state = CampaignPublishState.Published, int endsInDays = 30)
    {
        var now = Clock.GetUtcNow();
        var campaign = new Campaign
        {
            Id = Guid.NewGuid(),
            Name = "October glow",
            Type = CampaignType.Monthly,
            StartsAt = now.AddDays(-1),
            EndsAt = now.AddDays(endsInDays),
            PublishState = state,
        };
        Context.Campaigns.Add(campaign);
        await Context.SaveChangesAsync();
        return campaign.Id;
    }

    public async Task<Guid> OfferAsync(Guid campaignId)
    {
        var category = await CatalogueSeed.CategoryAsync(Context, $"Cat {Guid.NewGuid():N}");
        var service = await CatalogueSeed.ServiceAsync(Context, category, "Glow facial", 300m);
        var offer = new CampaignOffer
        {
            Id = Guid.NewGuid(),
            CampaignId = campaignId,
            ServiceId = service,
            Title = "Glow facial at half price",
            PromoPrice = 150m,
        };
        Context.CampaignOffers.Add(offer);
        await Context.SaveChangesAsync();
        return offer.Id;
    }

    public static Application.Notifications.Push.Dtos.SavePushNotificationRequest Draft(
        string topic = "FlashSale",
        string audience = "AllOptedIn",
        string link = "Offers",
        Guid? linkTargetId = null,
        Guid? campaignId = null,
        Guid? offerId = null,
        IReadOnlyList<Guid>? categoryIds = null,
        int? inactiveDays = null,
        string? imageUrl = null) =>
        new("Flash sale today", "30% off all facials until 8 PM.", imageUrl, topic, audience, categoryIds, inactiveDays,
            link, linkTargetId, campaignId, offerId);

    /// <summary>Creates a draft and sends it now with the current audience confirmed.</summary>
    public async Task<Guid> QueueNowAsync(Application.Notifications.Push.Dtos.SavePushNotificationRequest? request = null)
    {
        var draft = await Notifications.CreateAsync(request ?? Draft(), null);
        var audience = await Notifications.PreviewAudienceAsync(new(draft.Topic, draft.AudienceKind, draft.AudienceCategoryIds, draft.AudienceInactiveDays));
        await Notifications.SendNowAsync(draft.Id, new(audience.Devices), null);
        return draft.Id;
    }

    public void Dispose()
    {
        Context.Dispose();
        Database.Dispose();
    }
}
