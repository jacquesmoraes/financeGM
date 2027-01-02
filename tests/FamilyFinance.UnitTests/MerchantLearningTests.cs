using FamilyFinance.Application.Common;
using FamilyFinance.Core.Entities;
using FamilyFinance.Core.Enums;

namespace FamilyFinance.UnitTests;

public sealed class MerchantLearningTests
{
    [Fact]
    public void Resolve_prefers_merchant_already_stored_with_the_learning_key()
    {
        var learningKey = "PIX AGENDADO - LOJA TESTE";
        var canonical = Merchant("PIX AGENDADO - LOJA TESTE", DateTimeOffset.UtcNow.AddDays(-1));
        var legacy = Merchant("PIX AGENDADO - 15/01 LOJA TESTE 010/999", DateTimeOffset.UtcNow);

        var (picked, duplicates) = MerchantLearning.Resolve([legacy, canonical], learningKey);

        Assert.Equal(canonical.Id, picked!.Id);
        Assert.Equal(legacy.Id, Assert.Single(duplicates).Id);
    }

    private static Merchant Merchant(string normalizedName, DateTimeOffset updatedAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = normalizedName,
            NormalizedName = normalizedName,
            CategoryId = Guid.NewGuid(),
            Origin = MerchantOrigin.Manual,
            UpdatedAt = updatedAt
        };
}
