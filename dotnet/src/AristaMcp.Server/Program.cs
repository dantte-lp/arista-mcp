using AristaMcp.Server.Mcp;
using AristaMcp.Server.Services;

namespace AristaMcp.Server;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        ServerOptions options = ServerOptions.Parse(args);
        if (options.ShowHelp)
        {
            Console.WriteLine($"{ServerIdentity.Name} v{ServerIdentity.Version} — Multi-Protocol Agent RAG Server");
            return 0;
        }

        if (string.IsNullOrWhiteSpace(options.PostgresConnection))
        {
            await Console.Error.WriteLineAsync("Error: --pg-connection or RAG_PG_CONNECTION is required.");
            return 2;
        }

        return string.Equals(options.Transport, ServerOptions.TransportStdio, StringComparison.OrdinalIgnoreCase)
            ? await StdioHost.RunAsync(options)
            : await HttpHost.RunAsync(options);
    }
}
