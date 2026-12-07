using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AristaMcp.Server.Mcp;
using AristaMcp.Server.Protocols;
using AristaMcp.Server.Services;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Server;

namespace AristaMcp.Server;

public static class HttpHost
{
    [SuppressMessage("Security", "S5332", Justification = "Internal private-network HTTP MCP/A2A host.")]
    public static async Task<int> RunAsync(ServerOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        await using RagKnowledgeService knowledgeService = RagKnowledgeService.Initialize(options);
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls(string.Create(CultureInfo.InvariantCulture, $"http://{options.BindAddress}:{options.Port}"));
        ConfigureServices(builder.Services, knowledgeService, TimeProvider.System);
        await using WebApplication app = builder.Build();
        ConfigurePipeline(app, options);
        await app.RunAsync(cancellationToken);
        return 0;
    }

    public static void ConfigureServices(IServiceCollection services, IRagKnowledgeService knowledgeService, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(knowledgeService);
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.AddSingleton(knowledgeService);
        services.AddSingleton(sp => new A2aProtocolHandler(sp.GetRequiredService<IRagKnowledgeService>(), sp.GetRequiredService<TimeProvider>()));
        services.AddProblemDetails();
        services.AddOpenApi();
        services
            .AddMcpServer(static o => { o.ServerInfo = ServerIdentity.CreateImplementation(); o.ServerInstructions = ServerIdentity.Instructions; })
            .WithHttpTransport(static h => { h.Stateless = true; })
            .WithToolsFromAssembly(typeof(AristaMcpTools).Assembly)
            .WithResourcesFromAssembly(typeof(AristaMcpResources).Assembly)
            .WithPromptsFromAssembly(typeof(AristaMcpPrompts).Assembly);
    }

    public static void ConfigurePipeline(WebApplication app, ServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.Use(static async (context, next) =>
        {
            string reqId = context.Request.Headers.TryGetValue("X-Request-Id", out var ex) && !string.IsNullOrWhiteSpace(ex.ToString()) ? ex.ToString() : Guid.NewGuid().ToString("N");
            context.TraceIdentifier = reqId;
            context.Response.Headers["X-Request-Id"] = reqId;
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            string? origin = context.Request.Headers.Origin.FirstOrDefault();
            if (!OriginGuard.IsLocalOrigin(origin))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json; charset=utf-8";
                await context.Response.WriteAsync("{\"type\":\"https://httpstatuses.io/403\",\"title\":\"Forbidden origin\",\"status\":403,\"detail\":\"Remote Origin header rejected by DNS-rebinding guard.\"}", context.RequestAborted);
                return;
            }

            await next();
        });
        HttpProtocolEndpoints.MapAll(app, options);
    }
}
