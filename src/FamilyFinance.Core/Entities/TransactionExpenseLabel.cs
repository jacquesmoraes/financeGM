namespace FamilyFinance.Core.Entities;

public class TransactionExpenseLabel
{
    public Guid TransactionId { get; set; }
    public Guid ExpenseLabelId { get; set; }
    public Guid WorkspaceId { get; set; }
}
