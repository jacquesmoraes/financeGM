using System.Text.RegularExpressions;
using FamilyFinance.Core.Cards;
using FamilyFinance.Core.Enums;
using FamilyFinance.Core.Import;

namespace FamilyFinance.Core.Categorization;

public sealed record CategorizationRuleSpec(
    Guid Id,
    Guid CategoryId,
    string Pattern,
    RuleMatchType MatchType,
    int Priority,
    bool IsActive,
    Guid? InstitutionId,
    Guid? AccountId,
    Guid? CreditCardId,
    TransactionKind? KindOverride);

public sealed record MerchantSpec(Guid Id, string NormalizedName, Guid CategoryId);

public sealed record LearnedDescriptionSpec(string NormalizedDescription, Guid CategoryId);

public sealed record CategorizationInput(
    string OriginalDescription,
    string NormalizedDescription,
    TransactionKind Kind,
    FinancialDocumentType DocumentType,
    Guid? InstitutionId,
    Guid? AccountId,
    Guid? CreditCardId);

public sealed record CategorizationResult(
    Guid? CategoryId,
    decimal Confidence,
    CategorizationSource Source,
    TransactionKind Kind,
    bool NeedsReview,
    Guid? RuleId);

public static class CategorizationEngine
{
    public const decimal ReviewThreshold = 0.70m;

    public static CategorizationResult Categorize(
        CategorizationInput input,
        IReadOnlyList<CategorizationRuleSpec> rules,
        IReadOnlyList<MerchantSpec> merchants,
        IReadOnlyList<LearnedDescriptionSpec> learned,
        ExternalCategorizationSuggestion? external = null)
    {
        var kind = RefineKind(input);
        var normalized = InstallmentParser.Stem(string.IsNullOrWhiteSpace(input.NormalizedDescription)
            ? input.OriginalDescription
            : input.NormalizedDescription);

        foreach (var rule in rules.Where(x => x.IsActive).OrderByDescending(x => x.Priority).ThenBy(x => x.Pattern))
        {
            if (!ScopeMatches(rule, input) || !Matches(rule, normalized))
            {
                continue;
            }

            var confidence = rule.MatchType == RuleMatchType.Exact ? 0.96m : 0.90m;
            return Result(rule.CategoryId, confidence, CategorizationSource.UserRule, rule.KindOverride ?? kind, rule.Id);
        }

        var merchant = merchants.FirstOrDefault(item =>
        {
            var merchantName = InstallmentParser.Stem(item.NormalizedName);
            return !string.IsNullOrWhiteSpace(merchantName) && normalized.Contains(merchantName, StringComparison.Ordinal);
        });
        if (merchant is not null)
        {
            return Result(merchant.CategoryId, 0.92m, CategorizationSource.Merchant, kind, null);
        }

        var learnedHit = learned.FirstOrDefault(item => InstallmentParser.Stem(item.NormalizedDescription) == normalized);
        if (learnedHit is not null)
        {
            return Result(learnedHit.CategoryId, 0.88m, CategorizationSource.ExactDescription, kind, null);
        }

        MerchantSpec? bestFuzzy = null;
        var bestScore = 0m;
        foreach (var item in merchants)
        {
            var score = FuzzyMatcher.Score(normalized, InstallmentParser.Stem(item.NormalizedName));
            if (score > bestScore)
            {
                bestScore = score;
                bestFuzzy = item;
            }
        }

        if (bestFuzzy is not null && bestScore >= 0.86m)
        {
            return Result(bestFuzzy.CategoryId, Math.Round(bestScore, 2), CategorizationSource.FuzzyMerchant, kind, null);
        }

        if (external?.CategoryId is Guid externalCategory && external.Confidence >= ReviewThreshold)
        {
            return Result(externalCategory, external.Confidence, CategorizationSource.ExternalProvider, kind, null);
        }

        return new CategorizationResult(null, 0m, CategorizationSource.None, kind, NeedsCategory(kind), null);
    }

    public static TransactionKind RefineKind(CategorizationInput input)
    {
        if (input.Kind is TransactionKind.InvoicePayment or TransactionKind.Transfer)
        {
            return input.Kind;
        }

        if (input.DocumentType == FinancialDocumentType.InvestmentMovements)
        {
            return TransactionKind.Investment;
        }

        var text = input.NormalizedDescription;
        if (ContainsAny(text, "ESTORNO", "REEMBOLSO"))
        {
            return TransactionKind.Refund;
        }

        if (ContainsAny(text, "TARIFA", "ANUIDADE", "IOF", "JUROS"))
        {
            return TransactionKind.Fee;
        }

        return input.Kind;
    }

    private static CategorizationResult Result(
        Guid categoryId,
        decimal confidence,
        CategorizationSource source,
        TransactionKind kind,
        Guid? ruleId)
        => new(categoryId, confidence, source, kind, confidence < ReviewThreshold, ruleId);

    private static bool NeedsCategory(TransactionKind kind)
        => kind is TransactionKind.Expense or TransactionKind.Income or TransactionKind.Fee or TransactionKind.Refund or TransactionKind.Other;

    private static bool ScopeMatches(CategorizationRuleSpec rule, CategorizationInput input)
    {
        if (rule.InstitutionId is Guid institutionId && input.InstitutionId != institutionId)
        {
            return false;
        }

        if (rule.AccountId is Guid accountId && input.AccountId != accountId)
        {
            return false;
        }

        if (rule.CreditCardId is Guid cardId && input.CreditCardId != cardId)
        {
            return false;
        }

        return true;
    }

    private static bool Matches(CategorizationRuleSpec rule, string normalized)
    {
        var pattern = InstallmentParser.Stem(rule.Pattern);
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return false;
        }

        return rule.MatchType switch
        {
            RuleMatchType.Exact => normalized == pattern,
            RuleMatchType.StartsWith => normalized.StartsWith(pattern, StringComparison.Ordinal),
            RuleMatchType.Contains => normalized.Contains(pattern, StringComparison.Ordinal),
            RuleMatchType.Regex => SafeRegex(rule.Pattern, normalized),
            _ => false
        };
    }

    private static bool SafeRegex(string pattern, string normalized)
    {
        try
        {
            return Regex.IsMatch(normalized, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool ContainsAny(string text, params string[] tokens)
        => tokens.Any(token => text.Contains(token, StringComparison.Ordinal));
}
