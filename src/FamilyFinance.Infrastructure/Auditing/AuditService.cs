using FamilyFinance.Application.Abstractions;
using FamilyFinance.Core.Entities;

namespace FamilyFinance.Infrastructure.Auditing;

public sealed class AuditService : IAuditService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;

    public AuditService(IAppDbContext db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    public async Task WriteAsync(string action, string entityType, Guid? entityId, CancellationToken cancellationToken = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId,
            UserId = _currentUser.IsAuthenticated ? _currentUser.UserId : null,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            OccurredAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
    }
}
