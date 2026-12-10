using DeBliss.Domain.Common;

namespace DeBliss.Domain.Marketing;

/// <summary>
/// A marketing campaign shown on the customer offers page: a dated container
/// for flash and monthly offers. Campaigns are archived, never deleted, so a
/// booking made under one always stays explainable.
/// </summary>
public class Campaign : AuditableEntity
{
    public string Name { get; set; } = null!;

    public CampaignType Type { get; set; }

    public string? Description { get; set; }

    /// <summary>Main banner image (absolute https URL). Null falls back to the template's own artwork.</summary>
    public string? BannerImageUrl { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    public DateTimeOffset EndsAt { get; set; }

    public CampaignPublishState PublishState { get; set; }

    public CampaignTheme Theme { get; set; }

    public bool ShowFlashSection { get; set; } = true;

    public bool ShowMonthlySection { get; set; } = true;

    public int DisplayOrder { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public ICollection<CampaignOffer> Offers { get; set; } = new List<CampaignOffer>();

    /// <summary>The status at a moment: the owner's state first, then the dates.</summary>
    public CampaignStatus StatusAt(DateTimeOffset now) => PublishState switch
    {
        CampaignPublishState.Draft => CampaignStatus.Draft,
        CampaignPublishState.Archived => CampaignStatus.Archived,
        CampaignPublishState.Paused => now >= EndsAt ? CampaignStatus.Expired : CampaignStatus.Paused,
        _ when now >= EndsAt => CampaignStatus.Expired,
        _ when now < StartsAt => CampaignStatus.Scheduled,
        _ => CampaignStatus.Active
    };
}
