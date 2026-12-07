using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AristaMcp.Core.Models;
using AristaMcp.Server.Mcp;
using AristaMcp.Server.Services;

namespace AristaMcp.Server.Protocols;

public sealed record A2aAgentCard
{
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Version { get; init; }
    public required string ProtocolVersion { get; init; }
    public required Uri Url { get; init; }
    public required IReadOnlyList<A2aInterfaceDescriptor> SupportedInterfaces { get; init; }
    public required IReadOnlyList<string> DefaultInputModes { get; init; }
    public required IReadOnlyList<string> DefaultOutputModes { get; init; }
    public required A2aCapabilities Capabilities { get; init; }
    public required IReadOnlyList<A2aSkillDescriptor> Skills { get; init; }
}

public sealed record A2aInterfaceDescriptor
{
    public required Uri Url { get; init; }
    public required string ProtocolBinding { get; init; }
    public required string ProtocolVersion { get; init; }
}

public sealed record A2aCapabilities
{
    public bool Streaming { get; init; }
    public bool PushNotifications { get; init; }
    public bool StateTransitionHistory { get; init; }
}

public sealed record A2aSkillDescriptor
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required IReadOnlyList<string> Tags { get; init; }
    public required IReadOnlyList<string> Examples { get; init; }
}

public sealed record A2aTaskRecord
{
    public required string TaskId { get; init; }
    public required string ContextId { get; init; }
    public required string State { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
    public required string Query { get; init; }
    public required string StatusMessage { get; init; }
    public SearchResponse? SearchResponse { get; init; }
}

public sealed class A2aProtocolHandler
{
    public const string StateCompleted = "TASK_STATE_COMPLETED";
    public const string StateCanceled = "TASK_STATE_CANCELED";
    private const int MaxStoredTasks = 512;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private readonly IRagKnowledgeService _service;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, A2aTaskRecord> _tasks = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _taskOrder = new();

    public A2aProtocolHandler(IRagKnowledgeService service, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<A2aAgentCard> BuildAgentCardAsync(Uri baseUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        string cleanBase = baseUri.AbsoluteUri.TrimEnd('/');
        Uri rpcUri = new($"{cleanBase}/a2a/v1");
        CorpusStatusSnapshot status = await _service.GetStatusAsync(cancellationToken);

        return new A2aAgentCard
        {
            Name = ServerIdentity.Name,
            Description = string.Create(CultureInfo.InvariantCulture,
                $"Grounded Arista EOS & CloudVision RAG specialist over {status.DocumentCount} documents ({status.ChunkCount} chunks) powered by {status.ModelId} ({status.Dimension}d MRL) and {status.ActiveSearchBackend}."),
            Version = ServerIdentity.Version,
            ProtocolVersion = "1.0",
            Url = rpcUri,
            SupportedInterfaces = [new A2aInterfaceDescriptor { Url = rpcUri, ProtocolBinding = "JSONRPC", ProtocolVersion = "1.0" }],
            DefaultInputModes = ["text/plain", "application/json"],
            DefaultOutputModes = ["text/markdown", "application/json"],
            Capabilities = new A2aCapabilities { Streaming = false, PushNotifications = false, StateTransitionHistory = true },
            Skills =
            [
                new A2aSkillDescriptor
                {
                    Id = "search_arista_docs",
                    Name = "Hybrid Arista EOS & TOI Search",
                    Description = "Semantic + bilingual FTS RRF search across Arista EOS manuals, TOIs, EVPN/VXLAN, MLAG, BGP, CVP, and DMF.",
                    Tags = ["arista", "eos", "evpn", "vxlan", "mlag", "bgp", "cloudvision", "rag"],
                    Examples = ["How to configure EVPN VXLAN MLAG symmetric IRB in Arista EOS?", "Arista EOS BGP graceful restart and BFD timers"],
                },
            ],
        };
    }

    public async Task<string> HandleJsonRpcAsync(string requestBody, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(requestBody)) { return BuildErrorResponse(null, -32700, "Parse error: empty JSON-RPC payload."); }
        JsonDocument doc;
        try { doc = JsonDocument.Parse(requestBody); }
        catch (JsonException ex) { return BuildErrorResponse(null, -32700, $"Parse error: {ex.Message}"); }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { return BuildErrorResponse(null, -32600, "Invalid Request."); }
            JsonNode? idNode = root.TryGetProperty("id", out JsonElement idElem) ? JsonNode.Parse(idElem.GetRawText()) : null;
            if (!root.TryGetProperty("jsonrpc", out JsonElement verElem) || !string.Equals(verElem.GetString(), "2.0", StringComparison.Ordinal)) { return BuildErrorResponse(idNode, -32600, "Invalid Request: 'jsonrpc' must be '2.0'."); }
            if (!root.TryGetProperty("method", out JsonElement methodElem) || methodElem.ValueKind != JsonValueKind.String) { return BuildErrorResponse(idNode, -32600, "Invalid Request: 'method' is required."); }

            string method = methodElem.GetString() ?? string.Empty;
            JsonElement? paramsElem = root.TryGetProperty("params", out JsonElement p) ? p : null;

            return method switch
            {
                "message/send" or "SendMessage" => await HandleMessageSendAsync(idNode, paramsElem, cancellationToken),
                "tasks/get" or "GetTask" => HandleTasksGet(idNode, paramsElem),
                "tasks/cancel" or "CancelTask" => HandleTasksCancel(idNode, paramsElem),
                _ => BuildErrorResponse(idNode, -32601, $"Method not found: '{method}'."),
            };
        }
    }

    private async Task<string> HandleMessageSendAsync(JsonNode? idNode, JsonElement? paramsElem, CancellationToken ct)
    {
        if (paramsElem is null || paramsElem.Value.ValueKind != JsonValueKind.Object) { return BuildErrorResponse(idNode, -32602, "Invalid params."); }
        JsonElement p = paramsElem.Value;
        if (!p.TryGetProperty("message", out JsonElement msgElem) || msgElem.ValueKind != JsonValueKind.Object) { return BuildErrorResponse(idNode, -32602, "Invalid params: 'message' required."); }
        string queryText = ExtractTextFromMessage(msgElem);
        if (string.IsNullOrWhiteSpace(queryText) || queryText.Length > RagKnowledgeService.MaxQueryLength) { return BuildErrorResponse(idNode, -32602, "Invalid params: query invalid."); }

        SearchResponse searchResponse = await _service.SearchAsync(
            new SearchRequest(queryText, TryGetInt(p, "topK", 5), TryGetString(p, "category"), TryGetString(p, "product"), TryGetString(p, "version"), TryGetBool(p, "dedupPerSection"), WithDiagnostics: true),
            ct);

        string taskId = Guid.NewGuid().ToString("N");
        string contextId = TryGetString(msgElem, "contextId") ?? TryGetString(p, "contextId") ?? Guid.NewGuid().ToString("N");
        DateTimeOffset now = _timeProvider.GetUtcNow();
        A2aTaskRecord record = new()
        {
            TaskId = taskId, ContextId = contextId, State = StateCompleted, CreatedAtUtc = now, UpdatedAtUtc = _timeProvider.GetUtcNow(),
            Query = queryText, StatusMessage = string.Create(CultureInfo.InvariantCulture, $"Retrieved {searchResponse.TotalMatches} grounded passages."), SearchResponse = searchResponse,
        };
        StoreTask(record);
        return BuildTaskSuccessResponse(idNode, record);
    }

    private string HandleTasksGet(JsonNode? idNode, JsonElement? paramsElem)
    {
        string? taskId = ExtractTaskId(paramsElem);
        if (string.IsNullOrWhiteSpace(taskId)) { return BuildErrorResponse(idNode, -32602, "Invalid params: 'taskId' required."); }
        return _tasks.TryGetValue(taskId, out A2aTaskRecord? r) ? BuildTaskSuccessResponse(idNode, r) : BuildErrorResponse(idNode, -32004, $"Task not found: '{taskId}'.");
    }

    private string HandleTasksCancel(JsonNode? idNode, JsonElement? paramsElem)
    {
        string? taskId = ExtractTaskId(paramsElem);
        if (string.IsNullOrWhiteSpace(taskId)) { return BuildErrorResponse(idNode, -32602, "Invalid params: 'taskId' required."); }
        if (!_tasks.TryGetValue(taskId, out A2aTaskRecord? existing)) { return BuildErrorResponse(idNode, -32004, $"Task not found: '{taskId}'."); }
        A2aTaskRecord updated = existing with { State = StateCanceled, UpdatedAtUtc = _timeProvider.GetUtcNow(), StatusMessage = "Task canceled by caller." };
        _tasks[taskId] = updated;
        return BuildTaskSuccessResponse(idNode, updated);
    }

    private void StoreTask(A2aTaskRecord record)
    {
        if (_tasks.TryAdd(record.TaskId, record))
        {
            _taskOrder.Enqueue(record.TaskId);
            while (_tasks.Count > MaxStoredTasks && _taskOrder.TryDequeue(out string? oldest)) { _tasks.TryRemove(oldest, out _); }
        }
    }

    private static string ExtractTextFromMessage(JsonElement msgElem)
    {
        if (!msgElem.TryGetProperty("parts", out JsonElement partsElem) || partsElem.ValueKind != JsonValueKind.Array) { return TryGetString(msgElem, "text") ?? string.Empty; }
        List<string> pieces = [];
        for (int i = 0; i < partsElem.GetArrayLength(); i++)
        {
            if (partsElem[i].ValueKind == JsonValueKind.Object)
            {
                string? t = TryGetString(partsElem[i], "text");
                if (!string.IsNullOrWhiteSpace(t)) { pieces.Add(t.Trim()); }
            }
        }

        return string.Join("\n", pieces);
    }

    private static string? ExtractTaskId(JsonElement? p) => p is null || p.Value.ValueKind != JsonValueKind.Object ? null : TryGetString(p.Value, "taskId") ?? TryGetString(p.Value, "id");
    private static string? TryGetString(JsonElement obj, string prop) => obj.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int TryGetInt(JsonElement obj, string prop, int fb) => obj.TryGetProperty(prop, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : fb;
    private static bool TryGetBool(JsonElement obj, string prop) => obj.TryGetProperty(prop, out JsonElement v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False) && v.GetBoolean();

    private static string BuildTaskSuccessResponse(JsonNode? idNode, A2aTaskRecord record)
    {
        JsonArray artifacts = [];
        if (record.SearchResponse is not null)
        {
            artifacts.Add(new JsonObject
            {
                ["artifactId"] = $"{record.TaskId}-grounded-evidence",
                ["name"] = "grounded_arista_evidence",
                ["parts"] = new JsonArray
                {
                    new JsonObject { ["kind"] = "text", ["text"] = record.SearchResponse.GroundedSummary },
                    new JsonObject { ["kind"] = "data", ["data"] = JsonSerializer.SerializeToNode(record.SearchResponse, JsonOptions) },
                },
            });
        }

        JsonObject envelope = new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = idNode?.DeepClone(),
            ["result"] = new JsonObject
            {
                ["task"] = new JsonObject
                {
                    ["id"] = record.TaskId, ["taskId"] = record.TaskId, ["contextId"] = record.ContextId, ["state"] = record.State,
                    ["status"] = new JsonObject
                    {
                        ["state"] = record.State, ["timestamp"] = record.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture),
                        ["message"] = new JsonObject { ["role"] = "agent", ["parts"] = new JsonArray { new JsonObject { ["kind"] = "text", ["text"] = record.StatusMessage } } },
                    },
                    ["artifacts"] = artifacts,
                },
            },
        };
        return envelope.ToJsonString(JsonOptions);
    }

    private static string BuildErrorResponse(JsonNode? idNode, int code, string message) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = idNode?.DeepClone(), ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString(JsonOptions);
}
