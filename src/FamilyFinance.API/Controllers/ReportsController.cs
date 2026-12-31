using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public sealed class ReportsController : ControllerBase
{
    private readonly ReportService _reports;

    public ReportsController(ReportService reports)
    {
        _reports = reports;
    }

    [HttpGet("monthly")]
    public async Task<ActionResult<FinancialReportDto>> Monthly(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] string? view,
        CancellationToken cancellationToken)
        => Ok(await _reports.GetMonthlyAsync(year, month, view, cancellationToken));

    [HttpGet("annual")]
    public async Task<ActionResult<FinancialReportDto>> Annual(
        [FromQuery] int? year,
        [FromQuery] string? view,
        CancellationToken cancellationToken)
        => Ok(await _reports.GetAnnualAsync(year, view, cancellationToken));

    [HttpGet("monthly/pdf")]
    public async Task<IActionResult> MonthlyPdf(
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] string? view,
        CancellationToken cancellationToken)
    {
        var pdf = await _reports.GetMonthlyPdfAsync(year, month, view, cancellationToken);
        var stamp = $"{year ?? DateTime.Today.Year:D4}-{month ?? DateTime.Today.Month:D2}";
        return File(pdf, "application/pdf", $"relatorio-mensal-{stamp}.pdf");
    }

    [HttpGet("annual/pdf")]
    public async Task<IActionResult> AnnualPdf(
        [FromQuery] int? year,
        [FromQuery] string? view,
        CancellationToken cancellationToken)
    {
        var pdf = await _reports.GetAnnualPdfAsync(year, view, cancellationToken);
        return File(pdf, "application/pdf", $"relatorio-anual-{year ?? DateTime.Today.Year:D4}.pdf");
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] string? format,
        [FromQuery] int? year,
        [FromQuery] int? month,
        [FromQuery] string? view,
        CancellationToken cancellationToken)
    {
        var file = await _reports.ExportAsync(format, year, month, view, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
