using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Server;

namespace AristaMcp.Server.Mcp;

[McpServerPromptType]
public static class AristaMcpPrompts
{
    [McpServerPrompt(Name = "arista_eos_config")]
    [Description("Generate verified Arista EOS CLI configuration grounded in official EOS manuals and TOIs.")]
    public static ChatMessage EosConfig([Description("EOS feature or topology (e.g., 'EVPN VXLAN MLAG symmetric IRB').")] string feature)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);
        return new ChatMessage(ChatRole.User, string.Create(CultureInfo.InvariantCulture, $"""
            Design a verified Arista EOS configuration for: {feature}
            1. Call search_docs(query="{feature}", topK=8, dedupPerSection=true).
            2. Hydrate key CLI sections with lookup_section.
            3. Provide exact EOS CLI syntax, platform caveats/TCAM notes, show verification commands, and document citations.
            """));
    }

    [McpServerPrompt(Name = "arista_troubleshoot")]
    [Description("Troubleshoot an Arista EOS / CloudVision / MLAG / BGP / EVPN issue with show-command verification.")]
    public static ChatMessage Troubleshoot([Description("Observed symptom or protocol state.")] string symptom)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symptom);
        return new ChatMessage(ChatRole.User, string.Create(CultureInfo.InvariantCulture, $"""
            Troubleshoot the following Arista EOS issue using arista-mcp:
            Symptom: {symptom}
            1. Search both TOIs (category="toi") and manuals (category="manual") with dedupPerSection=true.
            2. Cite exact EOS show commands, root causes, and remediation steps from the retrieved passages.
            """));
    }

    [McpServerPrompt(Name = "arista_toi_compare")]
    [Description("Compare Arista EOS feature behavior and platform support across TOIs and manuals.")]
    public static ChatMessage ToiCompare([Description("Feature or protocol to analyze across TOIs.")] string topic)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        return new ChatMessage(ChatRole.User, string.Create(CultureInfo.InvariantCulture, $"""
            Compare Arista EOS TOIs and manuals for: {topic}
            1. Call search_docs(query="{topic}", category="toi", topK=6, dedupPerSection=true).
            2. Summarize feature evolution, supported platforms/EOS releases, CLI syntax changes, and citations.
            """));
    }
}
