using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Infrastructure.Import;

public sealed class XpMovementsOfxParser : IDocumentParser
{
    private readonly GenericOfxParser _generic = new();

    public string ParserId => "xp-movements-ofx";
    public string? InstitutionCode => "XP";
    public FinancialDocumentType DocumentType => FinancialDocumentType.InvestmentMovements;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Ofx;
    public string LayoutVersion => "xp-ofx-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Ofx || string.IsNullOrWhiteSpace(sampleText))
        {
            return 0m;
        }

        return sampleText.Contains("<BANKID>348", StringComparison.OrdinalIgnoreCase)
            || sampleText.Contains("BANCO XP", StringComparison.OrdinalIgnoreCase)
            ? 0.97m
            : 0m;
    }

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        var result = await _generic.ParseAsync(request, cancellationToken);
        return result with
        {
            DocumentType = FinancialDocumentType.InvestmentMovements,
            InstitutionCode = InstitutionCode
        };
    }
}
