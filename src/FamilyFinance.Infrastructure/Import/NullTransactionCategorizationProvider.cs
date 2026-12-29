using FamilyFinance.Core.Categorization;

namespace FamilyFinance.Infrastructure.Import;

public sealed class NullTransactionCategorizationProvider : ITransactionCategorizationProvider
{
    public Task<ExternalCategorizationSuggestion?> SuggestAsync(
        string normalizedDescription,
        CancellationToken cancellationToken)
        => Task.FromResult<ExternalCategorizationSuggestion?>(null);
}
