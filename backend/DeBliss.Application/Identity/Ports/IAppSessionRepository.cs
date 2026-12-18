using DeBliss.Domain.Identity;

namespace DeBliss.Application.Identity.Ports;

public interface IAppSessionRepository
{
    /// <summary>The session holding this token hash, tracked, ended or not.</summary>
    Task<AppSession?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Every not-yet-ended session of one family, tracked.</summary>
    Task<IReadOnlyList<AppSession>> ListOpenInFamilyAsync(Guid familyId, CancellationToken cancellationToken);

    void Add(AppSession session);
}
