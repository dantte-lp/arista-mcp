namespace AristaMcp.Core.Models;

public sealed record DocumentSummary(
    string DocumentId,
    string Slug,
    string Title,
    string? Url,
    string Category,
    string Product,
    string Version,
    string DocType,
    IReadOnlyList<string> Tags,
    int Pages,
    int SectionCount,
    int ChunkCount,
    string ContentSha256,
    DateTimeOffset IngestedAt);

public sealed record CategoryCount(string Category, int Documents, int Chunks);

public sealed record SectionLookupResult(
    string DocumentId,
    string SectionTitle,
    int ChunkCount,
    int PageStart,
    int PageEnd,
    string Body);

public sealed record SearchHitDto(
    int Rank,
    string ChunkId,
    string DocumentId,
    string DocumentTitle,
    string DocumentSlug,
    string? DocumentUrl,
    string Category,
    string Product,
    string Version,
    string SectionTitle,
    int PageStart,
    int PageEnd,
    string TextSha256,
    float DenseScore,
    float LexicalScore,
    float FusedScore,
    string Content,
    string Citation);

public sealed record SearchRequest(
    string Query,
    int TopK = 10,
    string? Category = null,
    string? Product = null,
    string? Version = null,
    bool DedupPerSection = false,
    bool WithDiagnostics = false,
    int EfSearch = 64);

public sealed record SearchResponse(
    string Query,
    string ExpandedQuery,
    string Backend,
    string EngineName,
    string ModelId,
    int Dimension,
    double EmbedMilliseconds,
    double SearchMilliseconds,
    bool CacheHit,
    int TotalMatches,
    IReadOnlyList<SearchHitDto> Results,
    string GroundedSummary);

public sealed record CorpusStatusSnapshot(
    bool Healthy,
    string? Reason,
    string ServerName,
    string ServerVersion,
    string Runtime,
    string Architecture,
    string SimdBackend,
    string ActiveSearchBackend,
    string EmbeddingEngine,
    string ModelId,
    int Dimension,
    int DocumentCount,
    int ChunkCount,
    string ChunkMerkleRootSha256,
    string VectorMerkleRootSha256,
    long CacheHits,
    long CacheMisses,
    int CacheEntries,
    DateTimeOffset StartedAtUtc,
    IReadOnlyList<string> Protocols);
