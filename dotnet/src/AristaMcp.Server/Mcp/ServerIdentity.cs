using ModelContextProtocol.Protocol;

namespace AristaMcp.Server.Mcp;

public static class ServerIdentity
{
    public const string Name = "arista-mcp";
    public const string Title = "Arista EOS & CloudVision Multi-Protocol RAG Server";
    public const string Version = "1.0.1";

    public const string Instructions =
        "Use search_docs for hybrid semantic + lexical retrieval across Arista EOS TOIs, configuration manuals, EVPN/VXLAN, MLAG, BGP, CloudVision, DMF, and AVD documentation. " +
        "Use lookup_section to hydrate full CLI configuration sections and list_categories/list_documents to inspect available guides.";

    public static Implementation CreateImplementation() => new() { Name = Name, Title = Title, Version = Version };
}
