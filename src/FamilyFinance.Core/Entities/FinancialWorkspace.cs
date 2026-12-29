using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Rules;

namespace FamilyFinance.Core.Entities;

public class FinancialWorkspace
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public WorkspaceType Type { get; set; }
    public string Currency { get; set; } = "BRL";
    public string TimeZone { get; set; } = "America/Sao_Paulo";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<WorkspaceMember> Members { get; set; } = new List<WorkspaceMember>();
    public ICollection<FinancialInstitution> Institutions { get; set; } = new List<FinancialInstitution>();
    public ICollection<FinancialAccount> Accounts { get; set; } = new List<FinancialAccount>();
    public ICollection<CreditCard> CreditCards { get; set; } = new List<CreditCard>();

    public static FinancialWorkspace CreatePersonal(string name, DateTimeOffset now)
    {
        WorkspaceRules.EnsurePersonalBootstrap(WorkspaceType.Personal);

        return new FinancialWorkspace
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Type = WorkspaceType.Personal,
            Currency = "BRL",
            TimeZone = "America/Sao_Paulo",
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}
