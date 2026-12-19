using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Identity.Dtos;
using DeBliss.Application.Identity.Ports;
using DeBliss.Domain.Identity;

namespace DeBliss.Application.Identity;

/// <summary>A refresh token handed to the app, shown once.</summary>
public sealed record AppSessionGrant(string RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>The result of a successful renewal: who is signed in and the next refresh token.</summary>
public sealed record AppSessionRenewal(
    AuthUserDto User,
    string? SecurityStamp,
    string RefreshToken,
    DateTimeOffset ExpiresAt);

/// <summary>Where a renewable sign-in is used. Each one admits only its own accounts.</summary>
public enum AppSessionAudience
{
    /// <summary>The customer and staff phone apps.</summary>
    Phone,

    /// <summary>The admin portal in a browser: owner and reception accounts.</summary>
    Portal,
}

public interface IAppSessionService
{
    /// <summary>
    /// Opens a renewable session for a signed-in user. Null when the account does
    /// not belong to <paramref name="audience"/>, is inactive, or <paramref name="presentedStamp"/> is stale.
    /// </summary>
    Task<AppSessionGrant?> StartAsync(
        Guid userId,
        string? presentedStamp,
        CancellationToken cancellationToken,
        AppSessionAudience audience = AppSessionAudience.Phone);

    /// <summary>Trades a refresh token for its successor; null when the token can no longer be used.</summary>
    Task<AppSessionRenewal?> RenewAsync(
        string refreshToken,
        CancellationToken cancellationToken,
        AppSessionAudience audience = AppSessionAudience.Phone);

    /// <summary>Ends the sign-in the token belongs to. Unknown tokens are ignored.</summary>
    Task EndAsync(string refreshToken, CancellationToken cancellationToken);
}

/// <summary>
/// Long-lived customer-app, staff-app and admin-portal sign-ins. A session lasts
/// <see cref="Lifetime"/> (<see cref="PortalLifetime"/> in the portal) from its last renewal, so an app that is opened now and then stays signed in, and
/// one left unused for that long signs in again. Sessions end on sign-out, on a
/// password reset, number change or account deletion (the security stamp changes),
/// when the account is deactivated, and when an already-rotated token is replayed.
/// </summary>
public sealed class AppSessionService(
    IAppSessionRepository sessions,
    IUserRepository users,
    IAuthService auth,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IAppSessionService
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90);

    /// <summary>Shorter than the phone apps: the portal shows the whole business.</summary>
    public static readonly TimeSpan PortalLifetime = TimeSpan.FromDays(30);

    /// <summary>
    /// How long a just-rotated token is still accepted. Covers an app that sent a
    /// renewal but lost the answer (network drop) and retries with the old token.
    /// </summary>
    public static readonly TimeSpan RetryGrace = TimeSpan.FromMinutes(2);

    private const int MaxTokenLength = 200;

    public async Task<AppSessionGrant?> StartAsync(
        Guid userId,
        string? presentedStamp,
        CancellationToken cancellationToken,
        AppSessionAudience audience = AppSessionAudience.Phone)
    {
        var state = await users.GetSessionStateAsync(userId, cancellationToken);

        if (state is not { IsActive: true } || !StampMatches(state.Value.SecurityStamp, presentedStamp))
        {
            return null;
        }

        var user = await auth.GetUserAsync(userId, cancellationToken);

        if (user is null || !IsEligible(user, audience))
        {
            return null;
        }

        var grant = Open(userId, Guid.NewGuid(), state.Value.SecurityStamp, audience);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return grant;
    }

    public async Task<AppSessionRenewal?> RenewAsync(
        string refreshToken,
        CancellationToken cancellationToken,
        AppSessionAudience audience = AppSessionAudience.Phone)
    {
        var session = await FindAsync(refreshToken, cancellationToken);

        if (session is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();

        if (session.EndedAt is { } endedAt)
        {
            var isRetry = session.EndReason == AppSessionEndReasons.Rotated && now - endedAt <= RetryGrace;

            if (!isRetry)
            {
                if (session.EndReason == AppSessionEndReasons.Rotated)
                {
                    // A token that was already traded is being replayed: someone
                    // else may hold a copy. End every live token of this sign-in.
                    await EndFamilyAsync(session.FamilyId, AppSessionEndReasons.ReuseDetected, now, cancellationToken);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }

                return null;
            }
        }
        else if (session.ExpiresAt <= now)
        {
            return null;
        }

        var state = await users.GetSessionStateAsync(session.UserId, cancellationToken);
        var user = state is { IsActive: true } && StampMatches(state.Value.SecurityStamp, session.SecurityStamp)
            ? await auth.GetUserAsync(session.UserId, cancellationToken)
            : null;

        if (user is null || !IsEligible(user, audience))
        {
            await EndFamilyAsync(session.FamilyId, AppSessionEndReasons.AccountChanged, now, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (session.EndedAt is null)
        {
            session.EndedAt = now;
            session.EndReason = AppSessionEndReasons.Rotated;
        }

        var grant = Open(session.UserId, session.FamilyId, state!.Value.SecurityStamp, audience);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AppSessionRenewal(user, state.Value.SecurityStamp, grant.RefreshToken, grant.ExpiresAt);
    }

    public async Task EndAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var session = await FindAsync(refreshToken, cancellationToken);

        if (session is null)
        {
            return;
        }

        await EndFamilyAsync(session.FamilyId, AppSessionEndReasons.SignedOut, clock.GetUtcNow(), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<AppSession?> FindAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var token = refreshToken?.Trim();

        if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength)
        {
            return null;
        }

        return await sessions.FindByTokenHashAsync(VerificationSecrets.HashToken(token), cancellationToken);
    }

    private AppSessionGrant Open(
        Guid userId,
        Guid familyId,
        string? securityStamp,
        AppSessionAudience audience)
    {
        var now = clock.GetUtcNow();
        var token = VerificationSecrets.NewToken();
        var expiresAt = now + (audience == AppSessionAudience.Portal ? PortalLifetime : Lifetime);

        sessions.Add(new AppSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = VerificationSecrets.HashToken(token),
            SecurityStamp = securityStamp,
            CreatedAt = now,
            ExpiresAt = expiresAt,
        });

        return new AppSessionGrant(token, expiresAt);
    }

    private async Task EndFamilyAsync(
        Guid familyId,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var open in await sessions.ListOpenInFamilyAsync(familyId, cancellationToken))
        {
            open.EndedAt = now;
            open.EndReason = reason;
        }
    }

    // Phone: customers, and team members using the staff app (the staff link is
    // present only while the staff record is active). Portal: owner and reception.
    private static bool IsEligible(AuthUserDto user, AppSessionAudience audience) =>
        audience == AppSessionAudience.Portal
            ? user.Roles.Contains(RoleNames.Owner) || user.Roles.Contains(RoleNames.Receptionist)
            : user.Roles.Contains(RoleNames.Customer)
                || (user.StaffId is not null && user.Roles.All(role => role == RoleNames.Staff));

    // Same rule as the access-token check: a user with no stamp yet accepts any
    // token; once a stamp exists the token must carry exactly that stamp.
    private static bool StampMatches(string? current, string? presented) =>
        current is null || current == presented;
}
