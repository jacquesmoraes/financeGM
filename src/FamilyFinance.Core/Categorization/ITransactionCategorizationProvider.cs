namespace FamilyFinance.Core.Categorization;

public sealed record ExternalCategorizationSuggestion(
    Guid? CategoryId,
    decimal Confidence,
    string? Reason);

public interface ITransactionCategorizationProvider
{
    Task<ExternalCategorizationSuggestion?> SuggestAsync(
        string normalizedDescription,
        CancellationToken cancellationToken);
}
