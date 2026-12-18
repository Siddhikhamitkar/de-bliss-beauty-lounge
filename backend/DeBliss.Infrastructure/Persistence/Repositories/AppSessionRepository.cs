using DeBliss.Application.Identity.Ports;
using DeBliss.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

public sealed class AppSessionRepository(DeBlissDbContext context) : IAppSessionRepository
{
    public Task<AppSession?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return context.AppSessions.FirstOrDefaultAsync(session => session.TokenHash == tokenHash, cancellationToken);
    }

    public async Task<IReadOnlyList<AppSession>> ListOpenInFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        // Includes rows added in this unit of work but not yet saved.
        var stored = await context.AppSessions
            .Where(session => session.FamilyId == familyId && session.EndedAt == null)
            .ToListAsync(cancellationToken);

        var pending = context.AppSessions.Local
            .Where(session => session.FamilyId == familyId && session.EndedAt == null);

        return stored.Union(pending).ToList();
    }

    public void Add(AppSession session) => context.AppSessions.Add(session);
}
