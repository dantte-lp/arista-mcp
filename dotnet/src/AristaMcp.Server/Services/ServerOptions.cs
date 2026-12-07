using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AristaMcp.Server.Services;

public sealed record ServerOptions
{
    public const string TransportStdio = "stdio";
    public const string TransportHttp = "http";

    public string Transport { get; init; } = TransportHttp;
    public required string PostgresConnection { get; init; }
    public required Uri EmbedderUri { get; init; }
    public string TenantId { get; init; } = "default";
    public string ModelId { get; init; } = "Snowflake/snowflake-arctic-embed-l-v2.0";
    public string QueryPrefix { get; init; } = "query: ";
    public int Dimension { get; init; } = 512;
    public int MaxLength { get; init; } = 256;
    public string BindAddress { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 17458;
    public Uri? PublicBaseUri { get; init; }
    public bool ShowHelp { get; init; }

    [SuppressMessage("Security", "S5332", Justification = "Internal private-network HTTP MCP/A2A host.")]
    public Uri EffectiveBaseUri
    {
        get
        {
            if (PublicBaseUri is not null)
            {
                return PublicBaseUri;
            }

            string host = string.Equals(BindAddress, "0.0.0.0", StringComparison.Ordinal) ? "127.0.0.1" : BindAddress;
            return new Uri(string.Create(CultureInfo.InvariantCulture, $"http://{host}:{Port}"));
        }
    }

    [SuppressMessage("Security", "S5332", Justification = "Loopback shared embedder URI on 127.0.0.1:17450.")]
    public static ServerOptions Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        bool showHelp = false;
        Dictionary<string, string> parsed = new(StringComparer.OrdinalIgnoreCase);

        int i = 0;
        while (i < args.Length)
        {
            string current = args[i];
            if (string.Equals(current, "--help", StringComparison.OrdinalIgnoreCase)
                || string.Equals(current, "-h", StringComparison.OrdinalIgnoreCase))
            {
                showHelp = true;
                i++;
                continue;
            }

            if (current.StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
            {
                parsed[current[2..]] = args[i + 1];
                i += 2;
                continue;
            }

            i++;
        }

        string transport = ResolveOption(parsed, "transport", "RAG_TRANSPORT", TransportHttp).ToUpperInvariant() switch
        {
            "STDIO" => TransportStdio,
            _ => TransportHttp,
        };

        string pgConn = ResolveOption(parsed, "pg-connection", "RAG_PG_CONNECTION", string.Empty);
        string embedderRaw = ResolveOption(parsed, "embedder-url", "RAG_EMBEDDER_URL", "http://127.0.0.1:17450");
        Uri embedderUri = Uri.TryCreate(embedderRaw, UriKind.Absolute, out Uri? parsedEmb) ? parsedEmb : new Uri("http://127.0.0.1:17450");
        string tenantId = ResolveOption(parsed, "tenant", "RAG_TENANT_ID", "default");
        string modelId = ResolveOption(parsed, "model-id", "RAG_MODEL_ID", "Snowflake/snowflake-arctic-embed-l-v2.0");
        string queryPrefix = ResolveOption(parsed, "query-prefix", "RAG_QUERY_PREFIX", "query: ");
        string dimRaw = ResolveOption(parsed, "dimension", "RAG_DIMENSION", "512");
        int dimension = int.TryParse(dimRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) && d > 0 ? d : 512;
        string bindAddress = ResolveOption(parsed, "bind", "RAG_BIND_ADDRESS", "127.0.0.1");
        string portRaw = ResolveOption(parsed, "port", "RAG_PORT", "17458");
        int port = int.TryParse(portRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && p is >= 1 and <= 65535 ? p : 17458;
        string? publicUrlRaw = ResolveOptional(parsed, "public-url", "RAG_PUBLIC_URL");
        Uri? publicBaseUri = !string.IsNullOrWhiteSpace(publicUrlRaw) && Uri.TryCreate(publicUrlRaw, UriKind.Absolute, out Uri? u) ? u : null;

        return new ServerOptions
        {
            Transport = transport,
            PostgresConnection = pgConn,
            EmbedderUri = embedderUri,
            TenantId = tenantId,
            ModelId = modelId,
            QueryPrefix = queryPrefix,
            Dimension = dimension,
            BindAddress = bindAddress,
            Port = port,
            PublicBaseUri = publicBaseUri,
            ShowHelp = showHelp,
        };
    }

    private static string ResolveOption(Dictionary<string, string> parsed, string cliKey, string envVar, string fallback)
    {
        if (parsed.TryGetValue(cliKey, out string? cliVal) && !string.IsNullOrWhiteSpace(cliVal))
        {
            return cliVal;
        }

        string? envVal = Environment.GetEnvironmentVariable(envVar);
        return !string.IsNullOrWhiteSpace(envVal) ? envVal : fallback;
    }

    private static string? ResolveOptional(Dictionary<string, string> parsed, string cliKey, string envVar)
    {
        if (parsed.TryGetValue(cliKey, out string? cliVal) && !string.IsNullOrWhiteSpace(cliVal))
        {
            return cliVal;
        }

        string? envVal = Environment.GetEnvironmentVariable(envVar);
        return !string.IsNullOrWhiteSpace(envVal) ? envVal : null;
    }
}
