using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/net-worth")]
public sealed class NetWorthController : ControllerBase
{
    private readonly NetWorthService _netWorth;

    public NetWorthController(NetWorthService netWorth)
    {
        _netWorth = netWorth;
    }

    [HttpGet]
    public async Task<ActionResult<NetWorthOverviewDto>> Get([FromQuery] DateOnly? asOf, CancellationToken cancellationToken)
        => Ok(await _netWorth.GetAsync(asOf, cancellationToken));

    [HttpPost("assets")]
    public async Task<ActionResult<PatrimonialAssetDto>> CreateAsset(UpsertPatrimonialAssetRequest request, CancellationToken cancellationToken)
        => Ok(await _netWorth.CreateAssetAsync(request, cancellationToken));

    [HttpPut("assets/{id:guid}")]
    public async Task<ActionResult<PatrimonialAssetDto>> UpdateAsset(Guid id, UpsertPatrimonialAssetRequest request, CancellationToken cancellationToken)
        => Ok(await _netWorth.UpdateAssetAsync(id, request, cancellationToken));

    [HttpPost("assets/{id:guid}/valuations")]
    public async Task<ActionResult<PatrimonialAssetDto>> AddAssetValuation(Guid id, UpsertValuationRequest request, CancellationToken cancellationToken)
        => Ok(await _netWorth.AddAssetValuationAsync(id, request, cancellationToken));

    [HttpPost("liabilities")]
    public async Task<ActionResult<LiabilityDto>> CreateLiability(UpsertLiabilityRequest request, CancellationToken cancellationToken)
        => Ok(await _netWorth.CreateLiabilityAsync(request, cancellationToken));

    [HttpPut("liabilities/{id:guid}")]
    public async Task<ActionResult<LiabilityDto>> UpdateLiability(Guid id, UpsertLiabilityRequest request, CancellationToken cancellationToken)
        => Ok(await _netWorth.UpdateLiabilityAsync(id, request, cancellationToken));

    [HttpPost("liabilities/{id:guid}/valuations")]
    public async Task<ActionResult<LiabilityDto>> AddLiabilityValuation(Guid id, UpsertValuationRequest request, CancellationToken cancellationToken)
        => Ok(await _netWorth.AddLiabilityValuationAsync(id, request, cancellationToken));
}
