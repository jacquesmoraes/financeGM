namespace FamilyFinance.Application.Abstractions;

public sealed record UserInfo(Guid Id, string Email, string DisplayName);

public interface IUserDirectory
{
    Task<UserInfo?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<UserInfo?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserInfo>> FindByIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default);
    Task<UserInfo> CreateAsync(string email, string password, string displayName, CancellationToken cancellationToken = default);
    Task<UserInfo?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken = default);
    Task<bool> AnyUsersAsync(CancellationToken cancellationToken = default);
}
