namespace FamilyFinance.Application.Abstractions;

public interface IAuditService
{
    Task WriteAsync(string action, string entityType, Guid? entityId, CancellationToken cancellationToken = default);
}
