using DeBliss.Domain.Common;
using DeBliss.Domain.Identity;
using DeBliss.Domain.Marketing;

namespace DeBliss.Domain.Notifications.Push;

/// <summary>
/// A push notification the owner writes and sends. Doubles as the dispatch
/// work item: a Scheduled row is claimed by one worker, expanded into one
/// <see cref="PushDelivery"/> per device, and finishes Sent, PartiallyFailed
/// or Failed. Only drafts can be edited or deleted (soft).
/// </summary>
public class PushNotification : AuditableEntity, ISoftDeletable
{
    public string Title { get; set; } = null!;
    public string Message { get; set; } = null!;

    /// <summary>Optional https image shown in the expanded notification.</summary>
    public string? ImageUrl { get; set; }

    public PushTopic Topic { get; set; }

    public PushAudienceKind AudienceKind { get; set; }

    /// <summary>Service category ids for <see cref="PushAudienceKind.BookedCategories"/>, comma separated.</summary>
    public string? AudienceCategoryIds { get; set; }

    /// <summary>Days without a visit for <see cref="PushAudienceKind.NotVisitedFor"/>.</summary>
    public int? AudienceInactiveDays { get; set; }

    public PushLinkTarget LinkTarget { get; set; }

    /// <summary>The campaign, offer, appointment or service id the link opens, when the target needs one.</summary>
    public Guid? LinkTargetId { get; set; }

    public Guid? CampaignId { get; set; }
    public Campaign? Campaign { get; set; }

    public Guid? CampaignOfferId { get; set; }
    public CampaignOffer? CampaignOffer { get; set; }

    public PushNotificationStatus Status { get; set; }

    /// <summary>When it should go out. Set for Scheduled; "send now" schedules for the current moment.</summary>
    public DateTimeOffset? ScheduledFor { get; set; }

    public DateTimeOffset? SendStartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Devices targeted when the audience was resolved at send time.</summary>
    public int TargetedDevices { get; set; }

    /// <summary>Why a send failed as a whole, e.g. no eligible devices.</summary>
    public string? FailureReason { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    public Guid? SentByUserId { get; set; }

    /// <summary>Worker lease, as for appointment reminders: a crashed worker's claim expires.</summary>
    public string? ClaimedBy { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<PushDelivery> Deliveries { get; set; } = new List<PushDelivery>();

    public PushCategory Category => PushTopics.CategoryOf(Topic);
}
