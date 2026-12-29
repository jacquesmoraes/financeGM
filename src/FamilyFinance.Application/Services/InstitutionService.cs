using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using FamilyFinance.Core.Entities;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class InstitutionService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditService _audit;
    private readonly IValidator<UpsertInstitutionRequest> _validator;

    public InstitutionService(
        IAppDbContext db,
        ICurrentUser currentUser,
        IAuditService audit,
        IValidator<UpsertInstitutionRequest> validator)
    {
        _db = db;
        _currentUser = currentUser;
        _audit = audit;
        _validator = validator;
    }

    public async Task<IReadOnlyList<InstitutionDto>> ListAsync(CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        return await _db.Institutions
            .OrderBy(x => x.Name)
            .Select(x => new InstitutionDto(x.Id, x.Name, x.Code, x.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<InstitutionDto> CreateAsync(UpsertInstitutionRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var entity = new FinancialInstitution
        {
            Id = Guid.NewGuid(),
            WorkspaceId = _currentUser.WorkspaceId!.Value,
            Name = request.Name.Trim(),
            Code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim().ToUpperInvariant(),
            IsActive = request.IsActive,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Institutions.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("institution.created", nameof(FinancialInstitution), entity.Id, cancellationToken);
        return new InstitutionDto(entity.Id, entity.Name, entity.Code, entity.IsActive);
    }

    public async Task<InstitutionDto> UpdateAsync(Guid id, UpsertInstitutionRequest request, CancellationToken cancellationToken)
    {
        EnsureWorkspace();
        await ValidationHelper.ValidateAsync(_validator, request, cancellationToken);

        var entity = await _db.Institutions.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new NotFoundException("Instituição não encontrada.");

        entity.Name = request.Name.Trim();
        entity.Code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim().ToUpperInvariant();
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.WriteAsync("institution.updated", nameof(FinancialInstitution), entity.Id, cancellationToken);
        return new InstitutionDto(entity.Id, entity.Name, entity.Code, entity.IsActive);
    }

    private void EnsureWorkspace()
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }
    }
}
