using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Application.Common;

public static class MerchantLearning
{
    public static List<Merchant> Matches(IEnumerable<Merchant> merchants, string learningKey) =>
        merchants
            .Where(item => DescriptionNormalizer.StableKey(item.NormalizedName) == learningKey)
            .ToList();

    public static Merchant? Canonical(IReadOnlyList<Merchant> matches, string learningKey) =>
        matches.FirstOrDefault(item => item.NormalizedName == learningKey)
        ?? matches
            .OrderByDescending(item => item.UpdatedAt)
            .ThenBy(item => item.Id)
            .FirstOrDefault();

    public static (Merchant? Canonical, IReadOnlyList<Merchant> Duplicates) Resolve(
        IEnumerable<Merchant> merchants,
        string learningKey)
    {
        var matches = Matches(merchants, learningKey);
        var canonical = Canonical(matches, learningKey);
        if (canonical is null)
        {
            return (null, []);
        }

        return (canonical, matches.Where(item => item.Id != canonical.Id).ToList());
    }
}
