using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Entities;

public class Merchant
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public Guid CategoryId { get; set; }
    public MerchantOrigin Origin { get; set; } = MerchantOrigin.Manual;
    public Guid? SourceRuleId { get; set; }
    public Guid? InstitutionId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? CreditCardId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public Category Category { get; set; } = null!;
}
