using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/backups")]
public sealed class BackupsController : ControllerBase
{
    private readonly BackupService _backups;
    private readonly IBackupRuntime _runtime;

    public BackupsController(BackupService backups, IBackupRuntime runtime)
    {
        _backups = backups;
        _runtime = runtime;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<BackupDto>>> List(CancellationToken cancellationToken)
        => Ok(await _backups.ListAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<BackupDto>> Create(CancellationToken cancellationToken)
        => Ok(await _backups.CreateAsync(cancellationToken));

    [HttpGet("{fileName}")]
    public async Task<IActionResult> Download(string fileName, CancellationToken cancellationToken)
    {
        var (content, name) = await _backups.OpenDownloadAsync(fileName, cancellationToken);
        return File(content, "application/zip", name);
    }

    [HttpDelete("{fileName}")]
    public async Task<IActionResult> Delete(string fileName, CancellationToken cancellationToken)
    {
        await _backups.DeleteAsync(fileName, cancellationToken);
        return NoContent();
    }

    [HttpPost("restore")]
    [RequestSizeLimit(FamilyFinance.Application.Backup.BackupLimits.MaxRestoreRequestBytes)]
    public async Task<IActionResult> Restore(
        [FromForm] IFormFile file,
        [FromForm] bool confirm,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { message = "Envie o arquivo de backup." });
        }

        if (file.Length > _runtime.MaxBackupZipBytes)
        {
            return BadRequest(new { message = "Envie um arquivo de backup de até 200 MB." });
        }

        await using var stream = file.OpenReadStream();
        await _backups.RestoreAsync(stream, file.Length, confirm, cancellationToken);
        return NoContent();
    }
}
