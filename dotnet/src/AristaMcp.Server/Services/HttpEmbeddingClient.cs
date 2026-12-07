using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using AristaMcp.Core.Math;

namespace AristaMcp.Server.Services;

public sealed class HttpEmbeddingClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly SocketsHttpHandler _handler;
    private readonly HttpClient _httpClient;
    private readonly Uri _embeddingsEndpoint;
    private readonly int _dimension;
    private readonly string _modelId;
    private bool _disposed;

    public HttpEmbeddingClient(Uri baseUri, int dimension, string modelId)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(dimension, 0);

        string cleanBase = baseUri.AbsoluteUri.TrimEnd('/');
        _embeddingsEndpoint = new Uri($"{cleanBase}/v1/embeddings");
        _dimension = dimension;
        _modelId = string.IsNullOrWhiteSpace(modelId) ? "Snowflake/snowflake-arctic-embed-l-v2.0" : modelId;

        _handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(5) };
        _httpClient = new HttpClient(_handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
    }

    public static string EngineName => "http-openvino-ir-fp16";

    public async Task<float[]> EmbedAsync(string text, int maxLength = 256, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        EmbedRequest payload = new([text], _modelId, _dimension, maxLength);
        using HttpResponseMessage response = await _httpClient.PostAsJsonAsync(_embeddingsEndpoint, payload, JsonOptions, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string err = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Shared embedder '{_embeddingsEndpoint}' returned HTTP {(int)response.StatusCode}: {err}"));
        }

        EmbedResponse? parsed = await response.Content.ReadFromJsonAsync<EmbedResponse>(JsonOptions, cancellationToken);
        if (parsed?.Data is null || parsed.Data.Count == 0)
        {
            throw new InvalidOperationException("Shared embedder returned an empty embedding payload.");
        }

        float[] raw = parsed.Data[0].Embedding;
        if (raw.Length < _dimension)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Shared embedder vector dimension {raw.Length} is smaller than expected {_dimension}."));
        }

        float[] vec = raw.Length == _dimension ? raw : raw[.._dimension];
        SimdVectorMath.NormalizeInPlace(vec);
        return vec;
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _httpClient.Dispose();
            _handler.Dispose();
            _disposed = true;
        }
    }

    private sealed record EmbedRequest(IReadOnlyList<string> Input, string Model, int Dimensions, int MaxLength);

    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Deserialized via System.Text.Json.")]
    private sealed record EmbedResponse(IReadOnlyList<EmbedItem> Data);

    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Deserialized via System.Text.Json.")]
    private sealed record EmbedItem(int Index, float[] Embedding);
}
