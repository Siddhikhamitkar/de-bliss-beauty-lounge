using DeBliss.Domain.Common;

namespace DeBliss.Domain.Scheduling;

/// <summary>
/// A customer's "can you fit me in?" request for a time the online calendar
/// shows as taken. It is not a booking: reception accepts it (which creates the
/// appointment, choosing the staff member) or declines it with a short message.
/// An unanswered request closes by itself at <see cref="ExpiresAt"/>.
/// </summary>
public class TimeRequest : Entity
{
    public Guid CustomerId { get; set; }

    public Guid ServiceId { get; set; }

    /// <summary>The service name when asked, so the request reads correctly if the service is renamed.</summary>
    public string ServiceNameSnapshot { get; set; } = null!;

    public int DurationMinutesSnapshot { get; set; }

    public DateTimeOffset RequestedStartsAt { get; set; }

    /// <summary>Optional note from the customer.</summary>
    public string? Note { get; set; }

    public TimeRequestStatus Status { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When an unanswered request closes (two hours before the requested time).</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RespondedAt { get; set; }

    public Guid? RespondedByUserId { get; set; }

    /// <summary>The salon's message to the customer when declining (optional).</summary>
    public string? ReplyMessage { get; set; }

    /// <summary>The appointment created when the request was accepted.</summary>
    public Guid? AppointmentId { get; set; }

    /// <summary>The status as of <paramref name="now"/>: a pending request past its expiry reads as expired.</summary>
    public TimeRequestStatus StatusAt(DateTimeOffset now) =>
        Status == TimeRequestStatus.Pending && now >= ExpiresAt ? TimeRequestStatus.Expired : Status;
}

public enum TimeRequestStatus
{
    Pending = 0,
    Accepted = 1,
    Declined = 2,
    Expired = 3,
    Cancelled = 4
}
