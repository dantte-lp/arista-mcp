---
name: arista-mcp
description: Grounded Arista EOS, CloudVision, EVPN/VXLAN, MLAG, BGP, DMF, and AVD documentation retrieval via arista-mcp Streamable HTTP MCP, A2A v1.0, and REST API.
---

# arista-mcp

Use `arista-mcp` whenever answering Arista EOS CLI, EVPN/VXLAN, MLAG, BGP, CloudVision Portal (CVP), DANZ Monitoring Fabric (DMF), or TOI feature questions.

## Protocol Workflow

1. **Discover categories**: call `list_categories` (`manual`, `toi`) or read `arista://categories`.
2. **Search hybrid index**: call `search_docs(query, topK=8, dedupPerSection=true)` (supports EN & RU queries and expands EOS/EVPN/VXLAN/MLAG/CVP/DMF/AVD/VARP/TCAM acronyms automatically).
3. **Hydrate CLI sections**: call `lookup_section(documentId, sectionTitle)` to verify full EOS CLI syntax, platform caveats, and `show` verification commands.
4. **Cite every claim**: include `[Document Title, section, p.X-Y, chunk_id]`. Never invent EOS CLI syntax or platform support limits outside retrieved passages.
