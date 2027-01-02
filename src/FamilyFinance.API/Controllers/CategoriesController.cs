using FamilyFinance.Application.Contracts;
using FamilyFinance.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FamilyFinance.API.Controllers;

[ApiController]
[Authorize]
[Route("api/categories")]
public sealed class CategoriesController : ControllerBase
{
    private readonly CategoryService _categories;

    public CategoriesController(CategoryService categories)
    {
        _categories = categories;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> List(CancellationToken cancellationToken)
        => Ok(await _categories.ListCategoriesAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<CategoryDto>> Create(UpsertCategoryRequest request, CancellationToken cancellationToken)
        => Ok(await _categories.CreateCategoryAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CategoryDto>> Update(Guid id, UpsertCategoryRequest request, CancellationToken cancellationToken)
        => Ok(await _categories.UpdateCategoryAsync(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _categories.DeleteCategoryAsync(id, cancellationToken);
        return NoContent();
    }
}

[ApiController]
[Authorize]
[Route("api/categorization-rules")]
public sealed class CategorizationRulesController : ControllerBase
{
    private readonly CategoryService _categories;

    public CategorizationRulesController(CategoryService categories)
    {
        _categories = categories;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategorizationRuleDto>>> List(CancellationToken cancellationToken)
        => Ok(await _categories.ListRulesAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<CategorizationRuleDto>> Create(UpsertCategorizationRuleRequest request, CancellationToken cancellationToken)
        => Ok(await _categories.CreateRuleAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CategorizationRuleDto>> Update(Guid id, UpsertCategorizationRuleRequest request, CancellationToken cancellationToken)
        => Ok(await _categories.UpdateRuleAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/apply")]
    public async Task<IActionResult> Apply(Guid id, CancellationToken cancellationToken)
    {
        await _categories.ApplyRuleAsync(id, cancellationToken);
        return NoContent();
    }
}
