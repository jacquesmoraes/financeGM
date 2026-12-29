using FamilyFinance.Core.Enums;

namespace FamilyFinance.Core.Seed;

public static class PersonalCategoryCatalog
{
    public static readonly IReadOnlyList<(string Name, string? Parent)> Categories =
    [
        ("Moradia", null),
        ("Alimentação", null),
        ("Supermercado", "Alimentação"),
        ("Hortifruti", "Alimentação"),
        ("Restaurantes", "Alimentação"),
        ("Lanches", "Alimentação"),
        ("Delivery", "Alimentação"),
        ("Transporte", null),
        ("Saúde", null),
        ("Educação", null),
        ("Lazer", null),
        ("Vestuário", null),
        ("Eletrônicos", null),
        ("Acessórios", "Eletrônicos"),
        ("Serviços e assinaturas", null),
        ("Animais de estimação", null),
        ("Impostos e taxas", null),
        ("Presentes", null),
        ("Viagens", null),
        ("Despesas financeiras", null),
        ("Outros", null)
    ];

    public static readonly IReadOnlyList<(string Pattern, string Category, string? Parent, RuleMatchType MatchType, int Priority)> Rules =
    [
        ("BRAPEL", "Lanches", "Alimentação", RuleMatchType.Contains, 80),
        ("DANIEL CAMINO", "Restaurantes", "Alimentação", RuleMatchType.Contains, 80),
        ("MINHA QUITANDINHA", "Supermercado", "Alimentação", RuleMatchType.Contains, 80),
        ("SMART MERCADO", "Supermercado", "Alimentação", RuleMatchType.Contains, 80),
        ("JIM.COM", "Hortifruti", "Alimentação", RuleMatchType.Contains, 80),
        ("CITY CASE", "Acessórios", "Eletrônicos", RuleMatchType.Contains, 80),
        ("TAYNA PAZ", "Acessórios", "Eletrônicos", RuleMatchType.Contains, 80)
    ];
}
