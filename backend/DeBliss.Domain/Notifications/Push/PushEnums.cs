namespace DeBliss.Domain.Notifications.Push;

/// <summary>The operating system a push device runs, as reported by the app.</summary>
public enum PushPlatform
{
    Ios = 0,
    Android = 1
}

/// <summary>
/// The three preference groups a customer controls. Marketing and engagement
/// need an explicit opt-in; appointment notices are essential and on by default
/// but can still be switched off.
/// </summary>
public enum PushCategory
{
    Marketing = 0,
    Appointment = 1,
    Engagement = 2
}

/// <summary>What a notification is about. Each topic belongs to exactly one <see cref="PushCategory"/>.</summary>
public enum PushTopic
{
    // Marketing
    NewOffer = 0,
    FlashSale = 1,
    LimitedSlots = 2,
    MonthlyCampaign = 3,
    SeasonalCampaign = 4,

    // Appointment (sent by the appointment notices, never as a bulk send)
    BookingConfirmation = 20,
    AppointmentReminder = 21,
    AppointmentRescheduled = 22,
    CancellationConfirmation = 23,

    // Customer engagement
    Welcome = 40,
    BirthdayOffer = 41,
    CustomerReward = 42,
    ReEngagement = 43
}

/// <summary>Lifecycle of an admin notification.</summary>
public enum PushNotificationStatus
{
    Draft = 0,
    Scheduled = 1,
    Sending = 2,
    Sent = 3,
    PartiallyFailed = 4,
    Failed = 5
}

/// <summary>Who a notification goes to. Every audience is further limited to customers whose preferences allow the topic.</summary>
public enum PushAudienceKind
{
    /// <summary>Every customer who opted in to the topic's category.</summary>
    AllOptedIn = 0,

    /// <summary>Customers who booked a service in one of the chosen service categories.</summary>
    BookedCategories = 1,

    /// <summary>Customers whose last completed visit is older than the chosen number of days.</summary>
    NotVisitedFor = 2,

    /// <summary>Customers whose birthday falls in the month the notification is sent.</summary>
    BirthdayThisMonth = 3,

    /// <summary>Customers who have never completed a visit.</summary>
    NeverVisited = 4
}

/// <summary>Where the app opens when the notification is tapped.</summary>
public enum PushLinkTarget
{
    Home = 0,
    Offers = 1,
    Campaign = 2,
    Offer = 3,
    Bookings = 4,
    Appointment = 5,
    Profile = 7
}

/// <summary>
/// One device's delivery. Submitted means Expo accepted it, not that the phone
/// showed it; Confirmed means Apple or Google accepted it (Expo receipt).
/// Unknown is a send whose outcome could not be read (for example a timeout):
/// it is never retried, so nobody gets the same notification twice.
/// </summary>
public enum PushDeliveryStatus
{
    Pending = 0,
    Submitting = 1,
    Submitted = 2,
    Confirmed = 3,
    Failed = 4,
    Unknown = 5
}

public static class PushTopics
{
    public static PushCategory CategoryOf(PushTopic topic) => (int)topic switch
    {
        < 20 => PushCategory.Marketing,
        < 40 => PushCategory.Appointment,
        _ => PushCategory.Engagement
    };
}
