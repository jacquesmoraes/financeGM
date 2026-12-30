using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class Installment
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid InstallmentPlanId { get; set; }
    public int Number { get; set; }
    public string CompetenceMonth { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public InstallmentStatus Status { get; set; } = InstallmentStatus.Projected;
    public Guid? PostedTransactionId { get; set; }

    public InstallmentPlan Plan { get; set; } = null!;
}
