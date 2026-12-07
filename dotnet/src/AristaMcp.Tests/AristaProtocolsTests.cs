using System.Text.Json;
using AristaMcp.Core.Models;
using AristaMcp.Core.Retrieval;
using AristaMcp.Server.Mcp;
using AristaMcp.Server.Protocols;
using AristaMcp.Server.Services;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using NetArchTest.Rules;
using Xunit;

namespace AristaMcp.Tests;

public sealed class AristaProtocolsTests
{
    private sealed class FakeKnowledgeService : IRagKnowledgeService
    {
        public Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken = default)
        {
            SearchHitDto hit = new(1, "doc-evpn:00001", "doc-evpn", "EVPN VXLAN Deployment Guide", "evpn-vxlan",
                "https://www.arista.com/en/um-eos", "manual", "eos", "4.33", "Symmetric IRB", 1, 2,
                new string('a', 64), 0.92f, 0.51f, 0.032f, "Configure router bgp EVPN.", "EVPN VXLAN Deployment Guide (Symmetric IRB, p.1-2, chunk=doc-evpn:00001)");
            return Task.FromResult(new SearchResponse(request.Query, QueryExpander.Expand(request.Query),
                "PostgreSQL 18 + pgvector halfvec(512) Hybrid RRF", "http-openvino-ir-fp16",
                "Snowflake/snowflake-arctic-embed-l-v2.0", 512, 11.2, 2.8, false, 1, [hit], "Grounded evidence"));
        }

        public Task<SectionLookupResult?> LookupSectionAsync(string documentId, string sectionTitle, CancellationToken cancellationToken = default) =>
            Task.FromResult<SectionLookupResult?>(string.Equals(documentId, "doc-evpn", StringComparison.Ordinal) ? new SectionLookupResult(documentId, sectionTitle, 1, 1, 1, "EVPN body.") : null);

        public Task<IReadOnlyList<DocumentSummary>> ListDocumentsAsync(string? category = null, string? product = null, string? version = null, int limit = 100, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DocumentSummary>>([new DocumentSummary("doc-evpn", "evpn-vxlan", "EVPN VXLAN Deployment Guide", "https://www.arista.com", "manual", "eos", "4.33", "manual", ["evpn"], 2, 1, 1, new string('b', 64), DateTimeOffset.UnixEpoch)]);

        public Task<IReadOnlyList<CategoryCount>> ListCategoriesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CategoryCount>>([new CategoryCount("manual", 100, 5000), new CategoryCount("toi", 50, 1200)]);

        public Task<DocumentSummary?> GetDocumentAsync(string documentId, CancellationToken cancellationToken = default) =>
            Task.FromResult<DocumentSummary?>(string.Equals(documentId, "doc-evpn", StringComparison.Ordinal) ? new DocumentSummary("doc-evpn", "evpn-vxlan", "EVPN VXLAN Deployment Guide", "https://www.arista.com", "manual", "eos", "4.33", "manual", ["evpn"], 2, 1, 1, new string('b', 64), DateTimeOffset.UnixEpoch) : null);

        public Task<CorpusStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new CorpusStatusSnapshot(true, null, ServerIdentity.Name, ServerIdentity.Version, ".NET 11", "X64", "AVX-512F",
                "PostgreSQL 18 + pgvector halfvec(512) Hybrid RRF", "http-openvino-ir-fp16", "Snowflake/snowflake-arctic-embed-l-v2.0", 512, 2491, 76623,
                new string('c', 64), new string('d', 64), 1, 1, 1, DateTimeOffset.UnixEpoch, ["MCP", "A2A v1.0", "llms.txt", "OpenAPI 3.2"]));
    }

    [Fact]
    public void QueryExpander_ExpandsAristaAcronymsOnce()
    {
        string expanded = QueryExpander.Expand("EVPN MLAG with EVPN VRF");
        Assert.Contains("EVPN (Ethernet VPN)", expanded, StringComparison.Ordinal);
        Assert.Contains("MLAG (Multi-chassis Link Aggregation)", expanded, StringComparison.Ordinal);
        Assert.Equal(1, expanded.Split("Ethernet VPN").Length - 1);
    }

    [Fact]
    public async Task McpTools_Resources_Prompts_A2a_And_LlmsTxt_WorkEndToEnd()
    {
        FakeKnowledgeService svc = new();
        AristaMcpTools tools = new(svc);
        CancellationToken ct = TestContext.Current.CancellationToken;

        Assert.Contains("doc-evpn:00001", await tools.SearchDocsAsync("EVPN MLAG", cancellationToken: ct), StringComparison.Ordinal);
        await Assert.ThrowsAsync<McpProtocolException>(async () => await tools.SearchDocsAsync(" ", cancellationToken: ct));
        Assert.Contains("EVPN body.", await tools.LookupSectionAsync("doc-evpn", "Symmetric IRB", ct), StringComparison.Ordinal);

        AristaMcpResources res = new(svc);
        TextResourceContents docRes = Assert.IsType<TextResourceContents>(await res.GetDocumentResourceAsync("doc-evpn", ct));
        Assert.Equal("arista://document/doc-evpn", docRes.Uri);

        ChatMessage prompt = AristaMcpPrompts.EosConfig("EVPN VXLAN");
        Assert.Contains("search_docs", prompt.Text, StringComparison.Ordinal);

        A2aProtocolHandler a2a = new(svc);
        string sendResp = await a2a.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":1,"method":"message/send","params":{"message":{"parts":[{"text":"EVPN MLAG"}]}}}""", ct);
        using JsonDocument doc = JsonDocument.Parse(sendResp);
        Assert.Equal(A2aProtocolHandler.StateCompleted, doc.RootElement.GetProperty("result").GetProperty("task").GetProperty("state").GetString());

        string llms = await LlmsTxtGenerator.GenerateAsync(new Uri("http://127.0.0.1:17458"), svc, ct);
        Assert.Contains("# arista-mcp", llms, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https:/www.arista.com/en/support/toi/eos-4-20-1f/13933-evpn-irb", "https://www.arista.com/en/support/toi/eos-4-20-1f/13933-evpn-irb")]
    [InlineData("http:/www.arista.com/en/um-eos", "http://www.arista.com/en/um-eos")]
    [InlineData("https://www.arista.com/en/um-eos", "https://www.arista.com/en/um-eos")]
    [InlineData("file://C:/SHARE/arista/EANTC-MPLSSDNNFV2020-WhitePaper.pdf", null)]
    [InlineData("repo://ioplane/arista-cvp-re/docs/notes/2026-07-14-p1-execution-log.md", null)]
    [InlineData("C:\\SHARE\\arista\\guide.pdf", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("http://localhost:8080/internal", null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void SourceLinkSanitizer_NormalizesOrDropsSourceLinks(string? input, string? expected)
    {
        Assert.Equal(expected, SourceLinkSanitizer.NormalizePublicLink(input));
    }

    [Fact]
    public void Architecture_CoreDoesNotDependOnServerOrNpgsql()
    {
        NetArchTest.Rules.TestResult result = Types.InAssembly(typeof(QueryExpander).Assembly)
            .ShouldNot().HaveDependencyOnAny("AristaMcp.Server", "Npgsql").GetResult();
        Assert.True(result.IsSuccessful);
    }
}
