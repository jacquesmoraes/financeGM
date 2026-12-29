using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FamilyFinance.Infrastructure.Identity;

public sealed class UserDirectory : IUserDirectory
{
    private readonly UserManager<ApplicationUser> _userManager;

    public UserDirectory(UserManager<ApplicationUser> userManager)
    {
        _userManager = userManager;
    }

    public async Task<UserInfo?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        return user is null ? null : ToInfo(user);
    }

    public async Task<UserInfo?> FindByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email);
        return user is null ? null : ToInfo(user);
    }

    public async Task<IReadOnlyList<UserInfo>> FindByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return [];
        }

        var users = await _userManager.Users
            .Where(x => idList.Contains(x.Id))
            .ToListAsync(cancellationToken);

        return users.Select(ToInfo).ToList();
    }

    public async Task<UserInfo> CreateAsync(string email, string password, string displayName, CancellationToken cancellationToken = default)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email.Trim().ToLowerInvariant(),
            Email = email.Trim().ToLowerInvariant(),
            DisplayName = displayName.Trim(),
            EmailConfirmed = true,
            CreatedAt = DateTimeOffset.UtcNow
        };

        var result = await _userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = result.Errors
                .GroupBy(x => x.Code)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Description).ToArray());
            throw new ValidationAppException(errors);
        }

        return ToInfo(user);
    }

    public async Task<UserInfo?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim().ToLowerInvariant());
        if (user is null)
        {
            return null;
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return null;
        }

        var valid = await _userManager.CheckPasswordAsync(user, password);
        if (!valid)
        {
            await _userManager.AccessFailedAsync(user);
            return null;
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return ToInfo(user);
    }

    public Task<bool> AnyUsersAsync(CancellationToken cancellationToken = default) =>
        _userManager.Users.AnyAsync(cancellationToken);

    private static UserInfo ToInfo(ApplicationUser user) =>
        new(user.Id, user.Email ?? string.Empty, user.DisplayName);
}
