using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Exceptions;
using FamilyFinance.Core.Rules;

namespace FamilyFinance.UnitTests;

public class AccountOwnershipRulesTests
{
    [Fact]
    public void Individual_account_requires_owner()
    {
        var exception = Assert.Throws<DomainException>(() =>
            AccountOwnershipRules.EnsureValid(AccountOwnership.Individual, null));

        Assert.Contains("titular", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Joint_account_cannot_have_single_owner()
    {
        var exception = Assert.Throws<DomainException>(() =>
            AccountOwnershipRules.EnsureValid(AccountOwnership.Joint, Guid.NewGuid()));

        Assert.Contains("conjunta", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Valid_individual_and_joint_accounts_are_accepted()
    {
        AccountOwnershipRules.EnsureValid(AccountOwnership.Individual, Guid.NewGuid());
        AccountOwnershipRules.EnsureValid(AccountOwnership.Joint, null);
    }
}
