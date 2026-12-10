using System.Text.RegularExpressions;
using DeBliss.Domain.Notifications.Push;

namespace DeBliss.Application.Notifications.Push;

/// <summary>Shared limits and the app link each notification opens.</summary>
public static partial class PushRules
{
    public const int TitleMaxLength = 80;
    public const int MessageMaxLength = 240;
    public const int ImageUrlMaxLength = 500;
    public const int MinInactiveDays = 7;
    public const int MaxInactiveDays = 730;
    public const int MaxCategoryIds = 50;
    public static readonly TimeSpan MinScheduleLead = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan MaxScheduleAhead = TimeSpan.FromDays(90);

    [GeneratedRegex(@"^Expo(nent)?PushToken\[[A-Za-z0-9_\-]{10,180}\]$")]
    private static partial Regex TokenPattern();

    [GeneratedRegex(@"^[A-Za-z0-9\-]{8,64}$")]
    private static partial Regex InstallationPattern();

    public static bool IsValidToken(string? token) => token is not null && TokenPattern().IsMatch(token);

    public static bool IsValidInstallationId(string? id) => id is not null && InstallationPattern().IsMatch(id);

    /// <summary>Targets that need an id to open.</summary>
    public static bool NeedsTargetId(PushLinkTarget target) =>
        target is PushLinkTarget.Campaign or PushLinkTarget.Offer or PushLinkTarget.Appointment;

    /// <summary>The expo-router path the app opens. The app checks it against its own routes before navigating.</summary>
    public static string LinkPath(PushLinkTarget target, Guid? id) => target switch
    {
        PushLinkTarget.Offers => "/offers",
        PushLinkTarget.Campaign when id is { } campaign => $"/campaign/{campaign}",
        PushLinkTarget.Offer when id is { } offer => $"/offer/{offer}",
        PushLinkTarget.Bookings => "/bookings",
        PushLinkTarget.Appointment when id is { } appointment => $"/appointment/{appointment}",
        PushLinkTarget.Profile => "/profile",
        _ => "/"
    };

    /// <summary>Android notification channel per category, so customers can silence marketing in the phone settings too.</summary>
    public static string ChannelFor(PushCategory category) => category switch
    {
        PushCategory.Marketing => "offers",
        PushCategory.Appointment => "appointments",
        _ => "updates"
    };

    public static IReadOnlyList<Guid> ParseIds(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? []
            : csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => Guid.TryParse(part, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty)
                .ToList();

    public static string? JoinIds(IReadOnlyList<Guid> ids) => ids.Count == 0 ? null : string.Join(',', ids);

    /// <summary>Final status from the delivery counts: nothing accepted is Failed, any loss is PartiallyFailed.</summary>
    public static PushNotificationStatus FinalStatus(int accepted, int lost) =>
        accepted == 0 ? PushNotificationStatus.Failed
        : lost > 0 ? PushNotificationStatus.PartiallyFailed
        : PushNotificationStatus.Sent;
}
