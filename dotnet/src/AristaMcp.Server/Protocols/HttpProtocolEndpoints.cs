using System.Text;
using AristaMcp.Core.Models;
using AristaMcp.Server.Services;

namespace AristaMcp.Server.Protocols;

public static class HttpProtocolEndpoints
{
    public static void MapAll(WebApplication app, ServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);

        app.MapMcp("/mcp");
        app.MapOpenApi("/openapi/v1.json");

        app.MapGet("/.well-known/agent-card.json", async (HttpContext ctx, A2aProtocolHandler a2a, CancellationToken ct) =>
            Results.Ok(await a2a.BuildAgentCardAsync(ResolveBaseUri(ctx, options), ct)))
            .WithName("GetA2aAgentCard").WithTags("A2A");

        app.MapPost("/a2a/v1", async (HttpContext ctx, A2aProtocolHandler a2a, CancellationToken ct) =>
        {
            using StreamReader reader = new(ctx.Request.Body, Encoding.UTF8);
            string body = await reader.ReadToEndAsync(ct);
            return Results.Content(await a2a.HandleJsonRpcAsync(body, ct), "application/json; charset=utf-8");
        }).WithName("InvokeA2aJsonRpc").WithTags("A2A");

        app.MapGet("/llms.txt", async (HttpContext ctx, IRagKnowledgeService svc, CancellationToken ct) =>
            Results.Content(await LlmsTxtGenerator.GenerateAsync(ResolveBaseUri(ctx, options), svc, ct), "text/plain; charset=utf-8"))
            .WithName("GetLlmsTxt").WithTags("Discovery");

        RouteGroupBuilder api = app.MapGroup("/api/v1").WithTags("Arista Knowledge API");

        api.MapPost("/search", async (SearchRequest? request, IRagKnowledgeService svc, CancellationToken ct) =>
        {
            if (request is null || string.IsNullOrWhiteSpace(request.Query))
            {
                return Results.Problem(title: "Invalid search request", detail: "Request body must contain a non-empty 'query' string.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (request.Query.Trim().Length > RagKnowledgeService.MaxQueryLength)
            {
                return Results.Problem(title: "Query too long", detail: $"Query exceeds maximum length of {RagKnowledgeService.MaxQueryLength} characters.", statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Ok(await svc.SearchAsync(request, ct));
        }).WithName("SearchAristaDocs");

        api.MapGet("/documents", async (string? category, string? product, string? version, int? limit, IRagKnowledgeService svc, CancellationToken ct) =>
        {
            IReadOnlyList<DocumentSummary> docs = await svc.ListDocumentsAsync(category, product, version, limit ?? 100, ct);
            return Results.Ok(new { count = docs.Count, documents = docs });
        }).WithName("ListAristaDocuments");

        api.MapGet("/documents/{documentId}", async (string documentId, IRagKnowledgeService svc, CancellationToken ct) =>
        {
            DocumentSummary? doc = await svc.GetDocumentAsync(documentId, ct);
            return doc is not null ? Results.Ok(doc) : Results.Problem(title: "Document not found", detail: $"Document '{documentId}' was not found.", statusCode: StatusCodes.Status404NotFound);
        }).WithName("GetAristaDocument");

        api.MapGet("/categories", async (IRagKnowledgeService svc, CancellationToken ct) =>
        {
            IReadOnlyList<CategoryCount> cats = await svc.ListCategoriesAsync(ct);
            return Results.Ok(new { count = cats.Count, categories = cats });
        }).WithName("ListAristaCategories");

        api.MapGet("/sections", async (string documentId, string sectionTitle, IRagKnowledgeService svc, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(documentId) || string.IsNullOrWhiteSpace(sectionTitle))
            {
                return Results.Problem(title: "Invalid section lookup", detail: "Both 'documentId' and 'sectionTitle' are required.", statusCode: StatusCodes.Status400BadRequest);
            }

            SectionLookupResult? sec = await svc.LookupSectionAsync(documentId, sectionTitle, ct);
            return sec is not null ? Results.Ok(sec) : Results.Problem(title: "Section not found", detail: $"Section '{sectionTitle}' was not found.", statusCode: StatusCodes.Status404NotFound);
        }).WithName("LookupAristaSection");

        api.MapGet("/status", async (IRagKnowledgeService svc, CancellationToken ct) => Results.Ok(await svc.GetStatusAsync(ct))).WithName("GetAristaStatus");

        app.MapGet("/healthz", () => Results.Ok(new { status = "ok" })).WithTags("Health");
        app.MapGet("/readyz", async (IRagKnowledgeService svc, CancellationToken ct) =>
        {
            CorpusStatusSnapshot status = await svc.GetStatusAsync(ct);
            return status.Healthy
                ? Results.Ok(new { status = "ready", documents = status.DocumentCount, chunks = status.ChunkCount, backend = status.ActiveSearchBackend })
                : Results.Problem(title: "Corpus not ready", detail: status.Reason ?? "PostgreSQL corpus is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }).WithTags("Health");
    }

    private static Uri ResolveBaseUri(HttpContext ctx, ServerOptions options)
    {
        if (options.PublicBaseUri is not null) { return options.PublicBaseUri; }
        if (ctx.Request.Host.HasValue && Uri.TryCreate($"{ctx.Request.Scheme}://{ctx.Request.Host.Value}", UriKind.Absolute, out Uri? u)) { return u; }
        return options.EffectiveBaseUri;
    }
}
