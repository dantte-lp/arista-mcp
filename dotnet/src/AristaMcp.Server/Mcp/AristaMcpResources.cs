using System.ComponentModel;
using System.Text.Json;
using AristaMcp.Core.Models;
using AristaMcp.Server.Services;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AristaMcp.Server.Mcp;

[McpServerResourceType]
public sealed class AristaMcpResources
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly IRagKnowledgeService _service;

    public AristaMcpResources(IRagKnowledgeService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
    }

    [McpServerResource(UriTemplate = "arista://catalog", Name = "Arista Document Catalog", MimeType = "application/json")]
    [Description("JSON catalog of top indexed Arista EOS TOIs and manuals.")]
    public async Task<ResourceContents> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DocumentSummary> docs = await _service.ListDocumentsAsync(limit: 200, cancellationToken: cancellationToken);
        return new TextResourceContents { Uri = "arista://catalog", MimeType = "application/json", Text = JsonSerializer.Serialize(docs, JsonOptions) };
    }

    [McpServerResource(UriTemplate = "arista://categories", Name = "Arista Categories", MimeType = "application/json")]
    [Description("JSON summary of Arista documentation categories and chunk counts.")]
    public async Task<ResourceContents> GetCategoriesAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CategoryCount> cats = await _service.ListCategoriesAsync(cancellationToken);
        return new TextResourceContents { Uri = "arista://categories", MimeType = "application/json", Text = JsonSerializer.Serialize(cats, JsonOptions) };
    }

    [McpServerResource(UriTemplate = "arista://status", Name = "Arista Server Status", MimeType = "application/json")]
    [Description("Live PostgreSQL 18 + shared OpenVINO embedder runtime status and Merkle roots.")]
    public async Task<ResourceContents> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        CorpusStatusSnapshot status = await _service.GetStatusAsync(cancellationToken);
        return new TextResourceContents { Uri = "arista://status", MimeType = "application/json", Text = JsonSerializer.Serialize(status, JsonOptions) };
    }

    [McpServerResource(UriTemplate = "arista://document/{documentId}", Name = "Arista Document", MimeType = "application/json")]
    [Description("Full metadata for a single Arista document by documentId.")]
    public async Task<ResourceContents> GetDocumentResourceAsync(string documentId, CancellationToken cancellationToken = default)
    {
        DocumentSummary? doc = await _service.GetDocumentAsync(documentId, cancellationToken);
        if (doc is null)
        {
            throw new McpProtocolException($"Resource arista://document/{documentId} not found.", McpErrorCode.InvalidParams);
        }

        return new TextResourceContents { Uri = $"arista://document/{doc.DocumentId}", MimeType = "application/json", Text = JsonSerializer.Serialize(doc, JsonOptions) };
    }
}
