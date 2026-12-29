using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class CategorizationRule
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid CategoryId { get; set; }
    public string Pattern { get; set; } = string.Empty;
    public RuleMatchType MatchType { get; set; } = RuleMatchType.Contains;
    public int Priority { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? InstitutionId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public TransactionKind? KindOverride { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Category Category { get; set; } = null!;
}
