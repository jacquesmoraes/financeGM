using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using FamilyFinance.Core.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/imports")]
public sealed class ImportsController : ControllerBase
{
    private readonly ImportService _imports;

    public ImportsController(ImportService imports)
    {
        _imports = imports;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ImportBatchSummaryDto>>> List(CancellationToken cancellationToken)
        => Ok(await _imports.ListAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ImportPreviewDto>> Get(Guid id, CancellationToken cancellationToken)
        => Ok(await _imports.GetAsync(id, cancellationToken));

    [HttpPost]
    [RequestSizeLimit(25_000_000)]
    public async Task<ActionResult<ImportPreviewDto>> Upload(
        [FromForm] List<IFormFile> files,
        [FromForm] Guid? accountId,
        [FromForm] Guid? creditCardId,
        [FromForm] Guid? institutionId,
        [FromForm] FinancialDocumentType? documentType,
        CancellationToken cancellationToken)
    {
        var streams = new List<Stream>();
        try
        {
            var uploaded = new List<UploadedImportFile>();
            foreach (var file in files)
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                uploaded.Add(new UploadedImportFile(file.FileName, file.ContentType, stream));
            }

            var preview = await _imports.UploadAsync(uploaded, accountId, creditCardId, institutionId, documentType, cancellationToken);
            return Ok(preview);
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    [HttpPost("{id:guid}/documents/{documentId:guid}/target")]
    public async Task<ActionResult<ImportPreviewDto>> SelectTarget(
        Guid id,
        Guid documentId,
        SelectImportTargetRequest request,
        CancellationToken cancellationToken)
        => Ok(await _imports.SelectTargetAsync(id, documentId, request, cancellationToken));

    [HttpPost("{id:guid}/documents/{documentId:guid}/csv-mapping")]
    public async Task<ActionResult<ImportPreviewDto>> MapCsv(
        Guid id,
        Guid documentId,
        CsvColumnMappingDto mapping,
        CancellationToken cancellationToken)
        => Ok(await _imports.ApplyCsvMappingAsync(id, documentId, mapping, cancellationToken));

    [HttpPatch("{id:guid}/records/{recordId:guid}")]
    public async Task<ActionResult<ImportPreviewDto>> UpdateRecord(
        Guid id,
        Guid recordId,
        UpdateImportRecordRequest request,
        CancellationToken cancellationToken)
        => Ok(await _imports.UpdateRecordAsync(id, recordId, request, cancellationToken));

    [HttpPatch("{id:guid}/records/{recordId:guid}/manual-match")]
    public async Task<ActionResult<ImportPreviewDto>> UpdateManualMatch(
        Guid id,
        Guid recordId,
        UpdateImportManualMatchRequest request,
        CancellationToken cancellationToken)
        => Ok(await _imports.UpdateManualMatchAsync(id, recordId, request, cancellationToken));

    [HttpPatch("{id:guid}/records/{recordId:guid}/category")]
    public async Task<ActionResult<ImportPreviewDto>> AssignCategory(
        Guid id,
        Guid recordId,
        AssignCategoryRequest request,
        CancellationToken cancellationToken)
        => Ok(await _imports.AssignRecordCategoryAsync(id, recordId, request, cancellationToken));

    [HttpGet("{id:guid}/position-replacement")]
    public async Task<ActionResult<PositionReplacementPreviewDto>> PositionReplacement(Guid id, CancellationToken cancellationToken)
        => Ok(await _imports.GetPositionReplacementPreviewAsync(id, cancellationToken));

    [HttpPost("{id:guid}/confirm")]
    public async Task<ActionResult<ImportPreviewDto>> Confirm(
        Guid id,
        [FromQuery] bool replacePositions,
        CancellationToken cancellationToken)
        => Ok(await _imports.ConfirmAsync(id, replacePositions, cancellationToken));

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        await _imports.CancelAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/reverse")]
    public async Task<IActionResult> Reverse(Guid id, CancellationToken cancellationToken)
    {
        await _imports.ReverseAsync(id, cancellationToken);
        return NoContent();
    }
}
