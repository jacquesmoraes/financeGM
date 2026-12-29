namespace FamilyFinance.Infrastructure.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "FamilyFinance";
    public string Audience { get; set; } = "FamilyFinance.Client";
    public int AccessTokenMinutes { get; set; } = 20;
}
