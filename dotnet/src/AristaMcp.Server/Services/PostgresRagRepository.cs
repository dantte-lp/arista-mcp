using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AristaMcp.Core.Models;
using AristaMcp.Core.Retrieval;
using Npgsql;
using Pgvector;

namespace AristaMcp.Server.Services;

public sealed class PostgresRagRepository : IAsyncDisposable
{
    private const string HybridRrfSql = """
        WITH dense_top AS (
            SELECT
                c.chunk_id, c.document_id, d.title, d.slug, d.url, d.category, d.product, d.version,
                c.section_title, c.page_start, c.page_end, c.text_sha256, c.content,
                (1.0 - (c.embedding_fp16 <=> $2))::real AS dense_score,
                ROW_NUMBER() OVER (ORDER BY c.embedding_fp16 <=> $2) AS dense_rank
            FROM rag_chunks c
            INNER JOIN rag_documents d ON d.tenant_id = c.tenant_id AND d.document_id = c.document_id
            WHERE c.tenant_id = $1
              AND ($6::text IS NULL OR lower(d.category) = lower($6))
              AND ($7::text IS NULL OR lower(d.product) = lower($7))
              AND ($8::text IS NULL OR lower(d.version) = lower($8))
            ORDER BY c.embedding_fp16 <=> $2
            LIMIT $4
        ),
        fts_top AS (
            SELECT
                c.chunk_id, c.document_id, d.title, d.slug, d.url, d.category, d.product, d.version,
                c.section_title, c.page_start, c.page_end, c.text_sha256, c.content,
                (
                    ts_rank_cd(c.fts_tsv, websearch_to_tsquery('english', $3)) +
                    ts_rank_cd(c.fts_tsv, websearch_to_tsquery('russian', $3))
                )::real AS fts_score,
                ROW_NUMBER() OVER (
                    ORDER BY (
                        ts_rank_cd(c.fts_tsv, websearch_to_tsquery('english', $3)) +
                        ts_rank_cd(c.fts_tsv, websearch_to_tsquery('russian', $3))
                    ) DESC
                ) AS fts_rank
            FROM rag_chunks c
            INNER JOIN rag_documents d ON d.tenant_id = c.tenant_id AND d.document_id = c.document_id
            WHERE c.tenant_id = $1
              AND ($6::text IS NULL OR lower(d.category) = lower($6))
              AND ($7::text IS NULL OR lower(d.product) = lower($7))
              AND ($8::text IS NULL OR lower(d.version) = lower($8))
              AND (
                  c.fts_tsv @@ websearch_to_tsquery('english', $3)
                  OR c.fts_tsv @@ websearch_to_tsquery('russian', $3)
              )
            ORDER BY fts_score DESC
            LIMIT $4
        )
        SELECT
            COALESCE(d.chunk_id, f.chunk_id), COALESCE(d.document_id, f.document_id),
            COALESCE(d.title, f.title), COALESCE(d.slug, f.slug), COALESCE(d.url, f.url),
            COALESCE(d.category, f.category), COALESCE(d.product, f.product), COALESCE(d.version, f.version),
            COALESCE(d.section_title, f.section_title), COALESCE(d.page_start, f.page_start),
            COALESCE(d.page_end, f.page_end), COALESCE(d.text_sha256, f.text_sha256),
            COALESCE(d.content, f.content),
            COALESCE(d.dense_score, 0.0::real), COALESCE(f.fts_score, 0.0::real),
            (COALESCE(1.0 / (60.0 + d.dense_rank), 0.0) + COALESCE(1.0 / (60.0 + f.fts_rank), 0.0))::real
        FROM dense_top d
        FULL OUTER JOIN fts_top f ON d.chunk_id = f.chunk_id
        ORDER BY 16 DESC
        LIMIT $5
        """;

    private readonly NpgsqlDataSource _dataSource;

    public PostgresRagRepository(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        NpgsqlDataSourceBuilder builder = new(connectionString);
        builder.UseVector();
        _dataSource = builder.Build();
    }

    public async Task<(IReadOnlyList<SearchHitDto> Hits, double ElapsedMs)> SearchHybridRrfAsync(
        string tenantId, ReadOnlyMemory<float> unitQueryEmbedding, string queryText,
        string? category, string? product, string? version,
        int fetchLimit, int candidatePool, int efSearch, CancellationToken cancellationToken = default)
    {
        HalfVector queryHalfVec = new(ToHalfArray(unitQueryEmbedding.Span));
        long t0 = Stopwatch.GetTimestamp();
        await using NpgsqlConnection conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync(cancellationToken);
        await SetTenantAndHnswAsync(conn, tx, tenantId, efSearch, cancellationToken);

        List<SearchHitDto> hits = new(fetchLimit);
        await using (NpgsqlCommand cmd = new(HybridRrfSql, conn, tx))
        {
            cmd.Parameters.AddWithValue(tenantId);
            cmd.Parameters.AddWithValue(queryHalfVec);
            cmd.Parameters.AddWithValue(queryText);
            cmd.Parameters.AddWithValue(candidatePool);
            cmd.Parameters.AddWithValue(fetchLimit);
            cmd.Parameters.AddWithValue((object?)category ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)product ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)version ?? DBNull.Value);

            await using NpgsqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
            int rank = 1;
            while (await reader.ReadAsync(cancellationToken))
            {
                string chunkId = reader.GetString(0);
                string docId = reader.GetString(1);
                string title = reader.GetString(2);
                string slug = reader.GetString(3);
                string? url = SourceLinkSanitizer.NormalizePublicLink(reader.GetString(4));
                string cat = reader.GetString(5);
                string prod = reader.GetString(6);
                string ver = reader.GetString(7);
                string sec = reader.GetString(8);
                int ps = reader.GetInt32(9);
                int pe = reader.GetInt32(10);
                string sha = reader.GetString(11);
                string content = reader.GetString(12);
                float dense = reader.GetFloat(13);
                float lex = reader.GetFloat(14);
                float rrf = reader.GetFloat(15);

                string secPart = string.IsNullOrWhiteSpace(sec) ? string.Empty : $"{sec}, ";
                string citation = string.Create(CultureInfo.InvariantCulture, $"{title} ({secPart}p.{ps}-{pe}, chunk={chunkId})");
                hits.Add(new SearchHitDto(rank++, chunkId, docId, title, slug, url, cat, prod, ver, sec, ps, pe, sha, dense, lex, rrf, content, citation));
            }
        }

        await tx.CommitAsync(cancellationToken);
        return (hits, Stopwatch.GetElapsedTime(t0).TotalMilliseconds);
    }

    public async Task<SectionLookupResult?> LookupSectionAsync(string tenantId, string documentId, string sectionTitle, CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(conn, tx, tenantId, cancellationToken);

        const string sql = "SELECT content, page_start, page_end FROM rag_chunks WHERE tenant_id = $1 AND document_id = $2 AND section_title = $3 ORDER BY chunk_index";
        List<string> texts = [];
        int minPage = int.MaxValue;
        int maxPage = 0;

        await using (NpgsqlCommand cmd = new(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue(tenantId);
            cmd.Parameters.AddWithValue(documentId);
            cmd.Parameters.AddWithValue(sectionTitle);
            await using NpgsqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                texts.Add(reader.GetString(0));
                int ps = reader.GetInt32(1);
                int pe = reader.GetInt32(2);
                if (ps < minPage) { minPage = ps; }
                if (pe > maxPage) { maxPage = pe; }
            }
        }

        await tx.CommitAsync(cancellationToken);
        if (texts.Count == 0)
        {
            return null;
        }

        int resolvedMin = minPage == int.MaxValue ? 1 : minPage;
        return new SectionLookupResult(documentId, sectionTitle, texts.Count, resolvedMin, System.Math.Max(1, maxPage), string.Join("\n\n", texts));
    }

    public async Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string tenantId, string? category, string? product, string? version, int limit, CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(conn, tx, tenantId, cancellationToken);

        const string sql = """
            SELECT document_id, slug, title, url, category, product, version, doc_type,
                   tags_json::text, pages, section_count, chunk_count, content_sha256, ingested_at
            FROM rag_documents
            WHERE tenant_id = $1
              AND ($2::text IS NULL OR lower(category) = lower($2))
              AND ($3::text IS NULL OR lower(product) = lower($3))
              AND ($4::text IS NULL OR lower(version) = lower($4))
            ORDER BY category, title
            LIMIT $5
            """;

        List<DocumentSummary> rows = new(System.Math.Min(limit, 500));
        await using (NpgsqlCommand cmd = new(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue(tenantId);
            cmd.Parameters.AddWithValue((object?)category ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)product ?? DBNull.Value);
            cmd.Parameters.AddWithValue((object?)version ?? DBNull.Value);
            cmd.Parameters.AddWithValue(limit);
            await using NpgsqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(await ReadDocumentAsync(reader, cancellationToken));
            }
        }

        await tx.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<IReadOnlyList<CategoryCount>> ListCategoriesAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(conn, tx, tenantId, cancellationToken);

        const string sql = "SELECT category, COUNT(*)::int, COALESCE(SUM(chunk_count), 0)::int FROM rag_documents WHERE tenant_id = $1 GROUP BY category ORDER BY category";
        List<CategoryCount> rows = [];
        await using (NpgsqlCommand cmd = new(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue(tenantId);
            await using NpgsqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(new CategoryCount(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2)));
            }
        }

        await tx.CommitAsync(cancellationToken);
        return rows;
    }

    public async Task<DocumentSummary?> GetDocumentAsync(string tenantId, string documentId, CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(conn, tx, tenantId, cancellationToken);

        const string sql = "SELECT document_id, slug, title, url, category, product, version, doc_type, tags_json::text, pages, section_count, chunk_count, content_sha256, ingested_at FROM rag_documents WHERE tenant_id = $1 AND document_id = $2 LIMIT 1";
        DocumentSummary? doc = null;
        await using (NpgsqlCommand cmd = new(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue(tenantId);
            cmd.Parameters.AddWithValue(documentId);
            await using NpgsqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                doc = await ReadDocumentAsync(reader, cancellationToken);
            }
        }

        await tx.CommitAsync(cancellationToken);
        return doc;
    }

    public async Task<(int DocCount, int ChunkCount, string ChunkMerkle, string VecMerkle)> GetCountsAndMerkleAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection conn = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlTransaction tx = await conn.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(conn, tx, tenantId, cancellationToken);

        const string sql = """
            SELECT
                (SELECT COUNT(*)::int FROM rag_documents WHERE tenant_id = $1),
                (SELECT COUNT(*)::int FROM rag_chunks WHERE tenant_id = $1),
                COALESCE((SELECT chunk_merkle_root_sha256 FROM rag_corpus_snapshots WHERE tenant_id = $1 ORDER BY created_at DESC LIMIT 1), ''),
                COALESCE((SELECT vector_merkle_root_sha256 FROM rag_corpus_snapshots WHERE tenant_id = $1 ORDER BY created_at DESC LIMIT 1), '')
            """;

        int docs = 0;
        int chunks = 0;
        string cm = string.Empty;
        string vm = string.Empty;
        await using (NpgsqlCommand cmd = new(sql, conn, tx))
        {
            cmd.Parameters.AddWithValue(tenantId);
            await using NpgsqlDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                docs = reader.GetInt32(0);
                chunks = reader.GetInt32(1);
                cm = reader.GetString(2);
                vm = reader.GetString(3);
            }
        }

        await tx.CommitAsync(cancellationToken);
        return (docs, chunks, cm, vm);
    }

    public ValueTask DisposeAsync() => _dataSource.DisposeAsync();

    private static async Task SetTenantAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string tenantId, CancellationToken ct)
    {
        await using NpgsqlCommand cmd = new("SELECT set_config('app.tenant_id', $1, true)", conn, tx);
        cmd.Parameters.AddWithValue(tenantId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task SetTenantAndHnswAsync(NpgsqlConnection conn, NpgsqlTransaction tx, string tenantId, int efSearch, CancellationToken ct)
    {
        await using NpgsqlCommand cmd = new("SELECT set_config('hnsw.ef_search', $1, true), set_config('hnsw.iterative_scan', 'strict_order', true), set_config('app.tenant_id', $2, true)", conn, tx);
        cmd.Parameters.AddWithValue(efSearch.ToString(CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue(tenantId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<DocumentSummary> ReadDocumentAsync(NpgsqlDataReader reader, CancellationToken ct)
    {
        string tagsRaw = reader.GetString(8);
        string[] tags = ParseTags(tagsRaw);
        return new DocumentSummary(
            reader.GetString(0), reader.GetString(1), reader.GetString(2), SourceLinkSanitizer.NormalizePublicLink(reader.GetString(3)),
            reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7),
            tags, reader.GetInt32(9), reader.GetInt32(10), reader.GetInt32(11),
            reader.GetString(12), await reader.GetFieldValueAsync<DateTimeOffset>(13, ct));
    }

    private static string[] ParseTags(string tagsRaw)
    {
        if (string.IsNullOrWhiteSpace(tagsRaw)) { return []; }
        try { return JsonSerializer.Deserialize<string[]>(tagsRaw) ?? []; }
        catch (JsonException) { return []; }
    }

    private static Half[] ToHalfArray(ReadOnlySpan<float> source)
    {
        Half[] dest = new Half[source.Length];
        for (int i = 0; i < source.Length; i++) { dest[i] = (Half)source[i]; }
        return dest;
    }
}
