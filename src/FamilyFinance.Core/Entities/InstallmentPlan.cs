namespace FamilyFinance.Core.Entities;

public class InstallmentPlan
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid CreditCardId { get; set; }
    public string Description { get; set; } = string.Empty;
    public string NormalizedDescription { get; set; } = string.Empty;
    public int TotalInstallments { get; set; }
    public decimal InstallmentAmount { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public string FirstCompetenceMonth { get; set; } = string.Empty;
    public bool NeedsReview { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<Installment> Installments { get; set; } = new List<Installment>();
}
