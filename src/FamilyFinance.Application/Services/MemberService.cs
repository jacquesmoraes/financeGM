using System.Globalization;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Application.Contracts;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Application.Services;

public sealed class MemberService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly IUserDirectory _users;

    public MemberService(IAppDbContext db, ICurrentUser currentUser, IUserDirectory users)
    {
        _db = db;
        _currentUser = currentUser;
        _users = users;
    }

    public async Task<IReadOnlyList<MemberDto>> ListAsync(CancellationToken cancellationToken)
    {
        if (_currentUser.WorkspaceId is null)
        {
            throw new ForbiddenException("Workspace não selecionado.");
        }

        var members = await _db.WorkspaceMembers
            .OrderBy(x => x.JoinedAt)
            .ToListAsync(cancellationToken);

        var users = await _users.FindByIdsAsync(members.Select(x => x.UserId), cancellationToken);
        var lookup = users.ToDictionary(x => x.Id);

        return members.Select(member =>
        {
            lookup.TryGetValue(member.UserId, out var user);
            return new MemberDto(
                member.UserId,
                user?.Email ?? string.Empty,
                user?.DisplayName ?? "Membro",
                member.Role,
                member.JoinedAt);
        }).OrderBy(member => member.DisplayName, StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), ignoreCase: true)).ToList();
    }
}
