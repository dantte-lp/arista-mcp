using AristaMcp.Server.Mcp;
using AristaMcp.Server.Services;
using ModelContextProtocol.Server;

namespace AristaMcp.Server;

public static class StdioHost
{
    public static async Task<int> RunAsync(ServerOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        await using RagKnowledgeService knowledgeService = RagKnowledgeService.Initialize(options);
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(static o => { o.LogToStandardErrorThreshold = LogLevel.Trace; });
        builder.Services.AddSingleton<IRagKnowledgeService>(knowledgeService);
        builder.Services
            .AddMcpServer(static o => { o.ServerInfo = ServerIdentity.CreateImplementation(); o.ServerInstructions = ServerIdentity.Instructions; })
            .WithStdioServerTransport()
            .WithToolsFromAssembly(typeof(AristaMcpTools).Assembly)
            .WithResourcesFromAssembly(typeof(AristaMcpResources).Assembly)
            .WithPromptsFromAssembly(typeof(AristaMcpPrompts).Assembly);
        using IHost host = builder.Build();
        await host.RunAsync(cancellationToken);
        return 0;
    }
}
