using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Rules;

namespace FamilyFinance.Core.Entities;

public class FinancialAccount
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid InstitutionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public AccountKind Kind { get; set; }
    public AccountOwnership Ownership { get; set; }
    public Guid? OwnerUserId { get; set; }
    public string Currency { get; set; } = "BRL";
    public bool IsActive { get; set; } = true;
    public string? ValidFromMonth { get; set; }
    public string? ValidToMonth { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public FinancialWorkspace Workspace { get; set; } = null!;
    public FinancialInstitution Institution { get; set; } = null!;

    public static FinancialAccount Create(
        Guid workspaceId,
        Guid institutionId,
        string name,
        AccountKind kind,
        AccountOwnership ownership,
        Guid? ownerUserId,
        DateTimeOffset now)
    {
        AccountOwnershipRules.EnsureValid(ownership, ownerUserId);

        return new FinancialAccount
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            InstitutionId = institutionId,
            Name = name.Trim(),
            Kind = kind,
            Ownership = ownership,
            OwnerUserId = ownerUserId,
            Currency = "BRL",
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void Update(
        string name,
        AccountKind kind,
        AccountOwnership ownership,
        Guid? ownerUserId,
        bool isActive,
        DateTimeOffset now)
    {
        AccountOwnershipRules.EnsureValid(ownership, ownerUserId);
        Name = name.Trim();
        Kind = kind;
        Ownership = ownership;
        OwnerUserId = ownerUserId;
        IsActive = isActive;
        UpdatedAt = now;
    }

    public void SetValidity(string? validFromMonth, string? validToMonth)
    {
        ValidFromMonth = NormalizeMonth(validFromMonth);
        ValidToMonth = NormalizeMonth(validToMonth);
    }

    private static string? NormalizeMonth(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
