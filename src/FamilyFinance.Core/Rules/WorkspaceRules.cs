using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Exceptions;

namespace FamilyFinance.Core.Rules;

public static class WorkspaceRules
{
    public static void EnsurePersonalBootstrap(WorkspaceType type)
    {
        if (type != WorkspaceType.Personal)
        {
            throw new DomainException("A primeira entrega permite apenas o workspace pessoal.");
        }
    }

    public static void EnsureOwnerCanInvite(WorkspaceRole role)
    {
        if (role != WorkspaceRole.Owner)
        {
            throw new DomainException("Somente o responsável pelo workspace pode convidar membros.");
        }
    }
}
