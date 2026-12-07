using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using AristaMcp.Core.Models;
using AristaMcp.Server.Services;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AristaMcp.Server.Mcp;

[McpServerToolType]
public sealed class AristaMcpTools
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly IRagKnowledgeService _service;

    public AristaMcpTools(IRagKnowledgeService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    [McpServerTool(Name = "search_docs", Title = "Search Arista Documentation", ReadOnly = true, Idempotent = true)]
    [Description("Hybrid semantic (Arctic-Embed-L-v2.0 512d MRL) + bilingual FTS RRF search across Arista EOS TOIs and manuals with automatic Arista acronym expansion.")]
    public async Task<string> SearchDocsAsync(
        [Description("Natural-language query, e.g. 'EVPN VXLAN MLAG symmetric IRB configuration'.")] string query,
        [Description("Max results (1-50, default 10).")] int topK = 10,
        [Description("Optional category filter ('toi' or 'manual').")] string? category = null,
        [Description("Optional product filter.")] string? product = null,
        [Description("Optional EOS/CVP version filter.")] string? version = null,
        [Description("Include per-stage diagnostics (dense/lexical/RRF scores and timings).")] bool withDiagnostics = false,
        [Description("Deduplicate results per document + section.")] bool dedupPerSection = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new McpProtocolException("Parameter 'query' must not be empty.", McpErrorCode.InvalidParams);
        }

        if (query.Trim().Length > RagKnowledgeService.MaxQueryLength)
        {
            throw new McpProtocolException(string.Create(CultureInfo.InvariantCulture, $"Query exceeds {RagKnowledgeService.MaxQueryLength} characters."), McpErrorCode.InvalidParams);
        }

        SearchResponse response = await _service.SearchAsync(new SearchRequest(query, topK, category, product, version, dedupPerSection, withDiagnostics), cancellationToken);
        return JsonSerializer.Serialize(response, JsonOptions);
    }

    [McpServerTool(Name = "lookup_section", Title = "Lookup Arista Document Section", ReadOnly = true, Idempotent = true)]
    [Description("Return full concatenated text of a named section within an Arista document in chunk order.")]
    public async Task<string> LookupSectionAsync(
        [Description("Exact document_id from search_docs or list_documents.")] string documentId,
        [Description("Exact section_title from search_docs.")] string sectionTitle,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(documentId) || string.IsNullOrWhiteSpace(sectionTitle))
        {
            throw new McpProtocolException("Parameters 'documentId' and 'sectionTitle' are required.", McpErrorCode.InvalidParams);
        }

        SectionLookupResult? sec = await _service.LookupSectionAsync(documentId, sectionTitle, cancellationToken);
        if (sec is null)
        {
            throw new McpProtocolException($"Section '{sectionTitle}' in document '{documentId}' was not found.", McpErrorCode.InvalidParams);
        }

        return JsonSerializer.Serialize(sec, JsonOptions);
    }

    [McpServerTool(Name = "list_documents", Title = "List Arista Documents", ReadOnly = true, Idempotent = true)]
    [Description("List Arista TOIs and manuals in the store, optionally filtered by category, product, or version.")]
    public async Task<string> ListDocumentsAsync(
        [Description("Optional category filter ('toi' or 'manual').")] string? category = null,
        [Description("Optional product filter.")] string? product = null,
        [Description("Optional version filter.")] string? version = null,
        [Description("Maximum rows returned (1-500, default 100).")] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DocumentSummary> docs = await _service.ListDocumentsAsync(category, product, version, limit, cancellationToken);
        return JsonSerializer.Serialize(new { count = docs.Count, documents = docs }, JsonOptions);
    }

    [McpServerTool(Name = "list_categories", Title = "List Arista Categories", ReadOnly = true, Idempotent = true)]
    [Description("List all Arista document categories with document and chunk counts.")]
    public async Task<string> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CategoryCount> cats = await _service.ListCategoriesAsync(cancellationToken);
        return JsonSerializer.Serialize(new { count = cats.Count, categories = cats }, JsonOptions);
    }

    [McpServerTool(Name = "get_document", Title = "Get Arista Document Metadata", ReadOnly = true, Idempotent = true)]
    [Description("Fetch full metadata and chunk count for a single Arista document.")]
    public async Task<string> GetDocumentAsync(
        [Description("Exact document_id from search_docs or list_documents.")] string documentId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(documentId))
        {
            throw new McpProtocolException("Parameter 'documentId' is required.", McpErrorCode.InvalidParams);
        }

        DocumentSummary? doc = await _service.GetDocumentAsync(documentId, cancellationToken);
        if (doc is null)
        {
            throw new McpProtocolException($"Document '{documentId}' was not found.", McpErrorCode.InvalidParams);
        }

        return JsonSerializer.Serialize(doc, JsonOptions);
    }

    [McpServerTool(Name = "get_status", Title = "Get Arista MCP Server Status", ReadOnly = true, Idempotent = true)]
    [Description("Return health, document/chunk counts, active PG18 + shared OpenVINO embedder backend, Merkle roots, and cache stats.")]
    public async Task<string> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        CorpusStatusSnapshot status = await _service.GetStatusAsync(cancellationToken);
        return JsonSerializer.Serialize(status, JsonOptions);
    }
}
