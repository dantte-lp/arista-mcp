using System.Collections.Frozen;
using System.Text;
using System.Text.RegularExpressions;

namespace AristaMcp.Core.Retrieval;

public static partial class QueryExpander
{
    private static readonly FrozenDictionary<string, string> Synonyms =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["EVPN"] = "Ethernet VPN",
            ["VXLAN"] = "Virtual Extensible LAN",
            ["MLAG"] = "Multi-chassis Link Aggregation",
            ["EOS"] = "Arista Extensible Operating System",
            ["CVP"] = "CloudVision Portal",
            ["DMF"] = "Arista DANZ Monitoring Fabric",
            ["BGP"] = "Border Gateway Protocol",
            ["OSPF"] = "Open Shortest Path First",
            ["LACP"] = "Link Aggregation Control Protocol",
            ["sFlow"] = "sampled flow",
            ["SR"] = "Segment Routing",
            ["MSS"] = "Multi-domain Segment Security",
            ["AVD"] = "Arista Validated Designs",
            ["LANZ"] = "Latency Analyzer",
            ["VARP"] = "Virtual ARP",
            ["VRRP"] = "Virtual Router Redundancy Protocol",
            ["VRF"] = "Virtual Routing and Forwarding",
            ["QoS"] = "Quality of Service",
            ["ACL"] = "Access Control List",
            ["TCAM"] = "Ternary Content-Addressable Memory",
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b[\w][\w\-]*\b", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordRegex();

    public static string Expand(string query)
    {
        ArgumentNullException.ThrowIfNull(query);

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        StringBuilder sb = new(query.Length + 32);
        int lastIndex = 0;

        foreach (Match m in WordRegex().Matches(query))
        {
            if (m.Index > lastIndex)
            {
                sb.Append(query, lastIndex, m.Index - lastIndex);
            }

            string token = m.Value;
            sb.Append(token);

            if (Synonyms.TryGetValue(token, out string? expansion) && seen.Add(token))
            {
                sb.Append(" (").Append(expansion).Append(')');
            }

            lastIndex = m.Index + m.Length;
        }

        if (lastIndex < query.Length)
        {
            sb.Append(query, lastIndex, query.Length - lastIndex);
        }

        return sb.ToString();
    }
}
