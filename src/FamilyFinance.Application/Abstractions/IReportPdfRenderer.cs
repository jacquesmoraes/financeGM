using FamilyFinance.Application.Contracts;

namespace FamilyFinance.Application.Abstractions;

public interface IReportPdfRenderer
{
    byte[] Render(FinancialReportDto report);
}
