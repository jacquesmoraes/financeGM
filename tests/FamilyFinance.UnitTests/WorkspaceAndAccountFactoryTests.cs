using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Exceptions;
using FamilyFinance.Core.Rules;
using FamilyFinance.Core.ValueObjects;

namespace FamilyFinance.UnitTests;

public class WorkspaceAndAccountFactoryTests
{
    [Fact]
    public void Personal_workspace_is_created_with_brazilian_defaults()
    {
        var workspace = FinancialWorkspace.CreatePersonal("Família", DateTimeOffset.UtcNow);

        Assert.Equal(WorkspaceType.Personal, workspace.Type);
        Assert.Equal("BRL", workspace.Currency);
        Assert.Equal("America/Sao_Paulo", workspace.TimeZone);
    }

    [Fact]
    public void Business_bootstrap_is_rejected_in_phase_one()
    {
        Assert.Throws<DomainException>(() => WorkspaceRules.EnsurePersonalBootstrap(WorkspaceType.Business));
    }

    [Fact]
    public void Only_owner_can_invite_members()
    {
        WorkspaceRules.EnsureOwnerCanInvite(WorkspaceRole.Owner);
        Assert.Throws<DomainException>(() => WorkspaceRules.EnsureOwnerCanInvite(WorkspaceRole.Member));
    }

    [Fact]
    public void Joint_account_factory_clears_owner()
    {
        var account = FinancialAccount.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Conta conjunta BB",
            AccountKind.Checking,
            AccountOwnership.Joint,
            null,
            DateTimeOffset.UtcNow);

        Assert.Null(account.OwnerUserId);
        Assert.Equal(AccountOwnership.Joint, account.Ownership);
    }

    [Fact]
    public void Money_rounds_to_two_decimal_places()
    {
        var money = new Money(10.456m);
        Assert.Equal(10.46m, money.Amount);
        Assert.Equal("BRL", money.Currency);
    }
}
