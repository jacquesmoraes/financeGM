namespace FamilyFinance.Core.Seed;

public static class PersonalInstitutionCatalog
{
    public static readonly IReadOnlyList<(string Name, string Code)> DefaultInstitutions =
    [
        ("Banco do Brasil", "BB"),
        ("Bradesco", "BRADESCO"),
        ("XP Investimentos", "XP"),
        ("Banco Inter", "INTER")
    ];
}
