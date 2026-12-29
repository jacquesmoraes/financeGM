namespace FamilyFinance.Application.Abstractions;

public sealed record AccessTokenResult(string AccessToken, DateTimeOffset ExpiresAt);

public interface ITokenService
{
    AccessTokenResult CreateAccessToken(Guid userId, string email, string displayName);
    string CreateRefreshToken();
    string HashToken(string token);
}
