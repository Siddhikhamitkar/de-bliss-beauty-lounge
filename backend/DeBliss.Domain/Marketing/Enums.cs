namespace DeBliss.Domain.Marketing;

/// <summary>What kind of campaign this is. Purely descriptive for the admin and the customer pages.</summary>
public enum CampaignType
{
    Flash = 0,
    Monthly = 1,
    Seasonal = 2
}

/// <summary>
/// The state the owner sets. Scheduled, Active and Expired are never stored:
/// they follow from the dates (see <see cref="Campaign.StatusAt"/>), so a
/// campaign switches on and off by itself with no background job.
/// </summary>
public enum CampaignPublishState
{
    Draft = 0,
    Published = 1,
    Paused = 2,
    Archived = 3
}

/// <summary>The status the admin and customers see, derived from the stored state and the dates.</summary>
public enum CampaignStatus
{
    Draft = 0,
    Scheduled = 1,
    Active = 2,
    Paused = 3,
    Expired = 4,
    Archived = 5
}

/// <summary>
/// One of the page templates the website and the app ship with. The server
/// only names a template; it never sends layout code.
/// </summary>
public enum CampaignTheme
{
    Signature = 0,
    Noir = 1,
    Festive = 2
}

/// <summary>Which section of the offers page an offer belongs to.</summary>
public enum OfferSection
{
    Flash = 0,
    Monthly = 1
}

/// <summary>
/// How an offer's bookable times are found. Automatic searches the live
/// calendar inside the offer's window; Manual offers only the start times the
/// owner reserved. Both are still checked against real staff availability.
/// </summary>
public enum OfferAvailabilityMode
{
    Automatic = 0,
    Manual = 1
}

/// <summary>Weekdays an offer can be booked on, as flags so one column holds the set.</summary>
[Flags]
public enum OfferWeekdays
{
    None = 0,
    Sunday = 1 << 0,
    Monday = 1 << 1,
    Tuesday = 1 << 2,
    Wednesday = 1 << 3,
    Thursday = 1 << 4,
    Friday = 1 << 5,
    Saturday = 1 << 6,
    All = Sunday | Monday | Tuesday | Wednesday | Thursday | Friday | Saturday
}
