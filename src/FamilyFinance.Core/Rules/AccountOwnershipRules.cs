using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Exceptions;

namespace FamilyFinance.Core.Rules;

public static class AccountOwnershipRules
{
    public static void EnsureValid(AccountOwnership ownership, Guid? ownerUserId)
    {
        if (ownership == AccountOwnership.Individual && ownerUserId is null)
        {
            throw new DomainException("Conta individual exige um titular.");
        }

        if (ownership == AccountOwnership.Joint && ownerUserId is not null)
        {
            throw new DomainException("Conta conjunta não possui titular único.");
        }
    }
}
