using AristaMcp.Core.Models;

namespace AristaMcp.Server.Services;

public interface IRagKnowledgeService
{
    Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken = default);
    Task<SectionLookupResult?> LookupSectionAsync(string documentId, string sectionTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string? category = null, string? product = null, string? version = null, int limit = 100, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CategoryCount>> ListCategoriesAsync(CancellationToken cancellationToken = default);
    Task<DocumentSummary?> GetDocumentAsync(string documentId, CancellationToken cancellationToken = default);
    Task<CorpusStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default);
}
