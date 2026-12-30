using FamilyFinance.Application.Import;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.Infrastructure.Import;

public sealed class InterCheckingOfxParser : IDocumentParser
{
    private readonly GenericOfxParser _generic = new();

    public string ParserId => "inter-checking-ofx";
    public string? InstitutionCode => "INTER";
    public FinancialDocumentType DocumentType => FinancialDocumentType.BankStatement;
    public FamilyFinance.Core.Enums.DocumentFormat Format => FamilyFinance.Core.Enums.DocumentFormat.Ofx;
    public string LayoutVersion => "inter-ofx-1";

    public decimal Score(string fileName, FamilyFinance.Core.Enums.DocumentFormat format, string? sampleText)
    {
        if (format != FamilyFinance.Core.Enums.DocumentFormat.Ofx || string.IsNullOrWhiteSpace(sampleText))
        {
            return 0m;
        }

        return sampleText.Contains("<BANKID>077", StringComparison.OrdinalIgnoreCase)
            || sampleText.Contains("INTER", StringComparison.OrdinalIgnoreCase)
            ? 0.97m
            : 0m;
    }

    public async Task<ParseResult> ParseAsync(ParseRequest request, CancellationToken cancellationToken)
    {
        var result = await _generic.ParseAsync(request, cancellationToken);
        var transactions = result.Transactions.Select(item =>
        {
            var outflow = item.SignedAmount < 0;
            return item with
            {
                Kind = outflow ? TransactionKind.Expense : TransactionKind.Income,
                SourceType = outflow ? "DEBIT" : "CREDIT"
            };
        }).ToList();

        return result with
        {
            DocumentType = FinancialDocumentType.BankStatement,
            InstitutionCode = InstitutionCode,
            Transactions = transactions
        };
    }
}
