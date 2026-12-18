using DeBliss.Domain.Common;

namespace DeBliss.Domain.Identity;

/// <summary>
/// One long-lived, renewable sign-in of the customer app on one phone. The app
/// keeps a random refresh token (only its SHA-256 is stored here) and trades it
/// for a fresh short-lived access token whenever it needs one. Every trade
/// rotates the refresh token: this row is closed as <see cref="AppSessionEndReasons.Rotated"/>
/// and a successor in the same <see cref="FamilyId"/> takes over, so a stolen,
/// already-used token is detected and ends the whole family.
/// </summary>
public class AppSession : Entity
{
    public Guid UserId { get; set; }

    /// <summary>Shared by every rotation of one sign-in; ending the family signs that phone out.</summary>
    public Guid FamilyId { get; set; }

    /// <summary>SHA-256 of the refresh token (base64url).</summary>
    public string TokenHash { get; set; } = null!;

    /// <summary>The user's security stamp when the token was issued; a different current stamp ends it.</summary>
    public string? SecurityStamp { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Set when the token can no longer be traded (rotated, signed out, account changed).</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>One of <see cref="AppSessionEndReasons"/>.</summary>
    public string? EndReason { get; set; }
}

public static class AppSessionEndReasons
{
    public const string Rotated = "Rotated";
    public const string SignedOut = "SignedOut";
    public const string ReuseDetected = "ReuseDetected";
    public const string AccountChanged = "AccountChanged";
}
