using FamilyFinance.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<FinancialWorkspace> Workspaces { get; }
    DbSet<WorkspaceMember> WorkspaceMembers { get; }
    DbSet<WorkspaceInvitation> WorkspaceInvitations { get; }
    DbSet<FinancialInstitution> Institutions { get; }
    DbSet<FinancialAccount> Accounts { get; }
    DbSet<CreditCard> CreditCards { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<ImportBatch> ImportBatches { get; }
    DbSet<ImportedDocument> ImportedDocuments { get; }
    DbSet<ImportRecord> ImportRecords { get; }
    DbSet<Transaction> Transactions { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default);
}
