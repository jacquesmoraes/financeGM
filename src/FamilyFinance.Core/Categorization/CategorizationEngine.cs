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

public sealed record MerchantSpec(
    Guid Id,
    string NormalizedName,
    Guid CategoryId,
    Guid? InstitutionId = null,
    Guid? AccountId = null,
    Guid? CreditCardId = null);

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
            if (!ScopeMatches(rule.InstitutionId, rule.AccountId, rule.CreditCardId, input) || !Matches(rule, normalized))
            {
                continue;
            }

            var confidence = rule.MatchType == RuleMatchType.Exact ? 0.96m : 0.90m;
            return Result(rule.CategoryId, confidence, CategorizationSource.UserRule, rule.KindOverride ?? kind, rule.Id);
        }

        var stable = DescriptionNormalizer.StableKey(normalized);
        if (DescriptionNormalizer.IsUsableLearningKey(stable))
        {
            var merchant = merchants.FirstOrDefault(item =>
            {
                var merchantName = DescriptionNormalizer.StableKey(item.NormalizedName);
                return DescriptionNormalizer.IsUsableLearningKey(merchantName)
                    && ScopeMatches(item.InstitutionId, item.AccountId, item.CreditCardId, input)
                    && stable.Contains(merchantName, StringComparison.Ordinal);
            });
            if (merchant is not null)
            {
                return Result(merchant.CategoryId, 0.92m, CategorizationSource.Merchant, kind, null);
            }

            var learnedHit = learned.FirstOrDefault(item => DescriptionNormalizer.StableKey(item.NormalizedDescription) == stable);
            if (learnedHit is not null)
            {
                return Result(learnedHit.CategoryId, 0.88m, CategorizationSource.ExactDescription, kind, null);
            }

            MerchantSpec? bestFuzzy = null;
            var bestScore = 0m;
            foreach (var item in merchants)
            {
                var merchantName = DescriptionNormalizer.StableKey(item.NormalizedName);
                if (!ScopeMatches(item.InstitutionId, item.AccountId, item.CreditCardId, input)
                    || !DescriptionNormalizer.IsUsableLearningKey(merchantName))
                {
                    continue;
                }

                var score = FuzzyMatcher.Score(stable, merchantName);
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
        }

        if (external?.CategoryId is Guid externalCategory && external.Confidence >= ReviewThreshold)
        {
            return Result(externalCategory, external.Confidence, CategorizationSource.ExternalProvider, kind, null);
        }

        return new CategorizationResult(null, 0m, CategorizationSource.None, kind, NeedsUncategorizedReview(kind), null);
    }

    public static TransactionKind RefineKind(CategorizationInput input)
    {
        var text = InstallmentParser.Stem(string.IsNullOrWhiteSpace(input.NormalizedDescription)
            ? input.OriginalDescription
            : input.NormalizedDescription);

        if (FinancialNatureRules.LooksLikeRefund(text))
        {
            return TransactionKind.Refund;
        }

        if (input.DocumentType == FinancialDocumentType.CreditCardInvoice
            && input.Kind == TransactionKind.InvoicePayment)
        {
            return FinancialNatureRules.LooksLikeInvoiceCreditPayment(text)
                ? TransactionKind.InvoicePayment
                : TransactionKind.Other;
        }

        if (input.Kind is TransactionKind.InvoicePayment or TransactionKind.Transfer)
        {
            return input.Kind;
        }

        if (input.DocumentType == FinancialDocumentType.InvestmentMovements)
        {
            return FinancialNatureRules.LooksLikeInvestmentYield(text)
                ? TransactionKind.Income
                : TransactionKind.Investment;
        }

        if (FinancialNatureRules.LooksLikeFee(text))
        {
            return TransactionKind.Fee;
        }

        if (input.DocumentType == FinancialDocumentType.BankStatement
            && FinancialNatureRules.LooksLikeInvoicePayment(text))
        {
            return TransactionKind.InvoicePayment;
        }

        if (input.DocumentType == FinancialDocumentType.BankStatement
            && FinancialNatureRules.LooksLikeInternalTransfer(text)
            && input.Kind is TransactionKind.Expense or TransactionKind.Income)
        {
            return TransactionKind.Other;
        }

        return input.Kind;
    }

    private static CategorizationResult Result(
        Guid categoryId,
        decimal confidence,
        CategorizationSource source,
        TransactionKind kind,
        Guid? ruleId)
        => new(categoryId, confidence, source, kind, kind == TransactionKind.Other || confidence < ReviewThreshold, ruleId);

    public static bool RequiresCategory(TransactionKind kind)
        => kind is TransactionKind.Expense or TransactionKind.Fee or TransactionKind.Refund;

    public static bool NeedsUncategorizedReview(TransactionKind kind)
        => kind == TransactionKind.Other || RequiresCategory(kind);

    public static bool EffectiveNeedsCategoryReview(TransactionKind kind, Guid? categoryId, bool storedNeedsReview)
    {
        if (kind == TransactionKind.Other)
        {
            return true;
        }

        if (!RequiresCategory(kind) && categoryId is null)
        {
            return false;
        }

        if (RequiresCategory(kind) && categoryId is null)
        {
            return true;
        }

        return storedNeedsReview;
    }

    private static bool ScopeMatches(Guid? institutionId, Guid? accountId, Guid? cardId, CategorizationInput input)
    {
        if (institutionId is Guid institution && input.InstitutionId != institution)
        {
            return false;
        }

        if (accountId is Guid account && input.AccountId != account)
        {
            return false;
        }

        if (cardId is Guid card && input.CreditCardId != card)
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

        if (MatchesPattern(rule.MatchType, rule.Pattern, pattern, normalized))
        {
            return true;
        }

        if (rule.MatchType is RuleMatchType.Regex)
        {
            return false;
        }

        var stablePattern = DescriptionNormalizer.StableKey(pattern);
        var stableInput = DescriptionNormalizer.StableKey(normalized);
        if (!DescriptionNormalizer.IsUsableLearningKey(stablePattern) || stableInput.Length == 0)
        {
            return false;
        }

        return MatchesPattern(rule.MatchType, stablePattern, stablePattern, stableInput);
    }

    private static bool MatchesPattern(RuleMatchType matchType, string rawPattern, string pattern, string value)
        => matchType switch
        {
            RuleMatchType.Exact => value == pattern,
            RuleMatchType.StartsWith => value.StartsWith(pattern, StringComparison.Ordinal),
            RuleMatchType.Contains => value.Contains(pattern, StringComparison.Ordinal),
            RuleMatchType.Regex => SafeRegex(rawPattern, value),
            _ => false
        };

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
}
