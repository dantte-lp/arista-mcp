<div align="center">

<img src="docs/assets/logo.svg" alt="arista-mcp logo" width="160" height="160" />

# arista-mcp

**Multi-Protocol Arista EOS & CloudVision RAG Server (.NET 11 · PostgreSQL 18 + pgvector · Shared OpenVINO IR FP16)**

[![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![MCP 2.4.1](https://img.shields.io/badge/MCP-2.4.1-0A7E8C)](https://modelcontextprotocol.io/)
[![A2A v1.0](https://img.shields.io/badge/A2A-v1.0-1D4ED8)](https://a2a-protocol.org/)
[![OpenAPI 3.2](https://img.shields.io/badge/OpenAPI-3.2.0-6BA539)](https://spec.openapis.org/oas/latest.html)
[![PostgreSQL 18](https://img.shields.io/badge/PostgreSQL-18.7%20%2B%20pgvector-336791?logo=postgresql&logoColor=white)](https://www.postgresql.org/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

</div>

---

## Overview

`arista-mcp` is a lightweight, zero-model `.NET 11` multi-protocol agent knowledge server over **2,491 Arista EOS manuals & TOIs and 76,623 chunks** (EOS, EVPN/VXLAN, MLAG, BGP, CloudVision, DMF, AVD, LANZ). Embeddings are computed offline on GPU with **`Snowflake/snowflake-arctic-embed-l-v2.0` @ 512d MRL** (`MRR@10 = 0.7731`, `Hit@1 = 72.1%` on 111 Arista golden queries) and served on CPU via a single shared **OpenVINO IR FP16** embedder (`http://127.0.0.1:17450`, zero ONNX files at runtime) backed by **PostgreSQL 18.7** (`uuidv7()`, `halfvec(512)` HNSW, bilingual EN+RU FTS GIN, and Row-Level Security).

## Protocols & Surfaces

| Protocol | Endpoint | Capabilities |
|---|---|---|
| **MCP** (Streamable HTTP & `stdio`) | `POST /mcp` | 6 read-only/idempotent tools (`search_docs`, `lookup_section`, `list_documents`, `list_categories`, `get_document`, `get_status`), 4 resource templates (`arista://catalog`, `arista://categories`, `arista://status`, `arista://document/{documentId}`), 3 prompts |
| **A2A v1.0** | `GET /.well-known/agent-card.json`, `POST /a2a/v1` | Agent Card discovery + JSON-RPC 2.0 `message/send`, `tasks/get`, `tasks/cancel` |
| **llms.txt** | `GET /llms.txt` | Machine-readable agent manifest & category index |
| **OpenAPI 3.2 + REST** | `GET /openapi/v1.json`, `/api/v1/*` | `/api/v1/search`, `/api/v1/documents`, `/api/v1/categories`, `/api/v1/sections`, `/api/v1/status` with RFC 9457 `ProblemDetails` |
| **Health & Security** | `GET /healthz`, `GET /readyz` | Live PG18 readiness check, DNS-rebinding `OriginGuard` (CVE-2025-49596), `X-Request-Id`, `nosniff`, `DENY` |

## Quick Start

```bash
dotnet test dotnet/AristaMcp.slnx -c Release
dotnet run --project dotnet/src/AristaMcp.Server -- \
  --transport http --bind 127.0.0.1 --port 17458 \
  --embedder-url http://127.0.0.1:17450 \
  --pg-connection "Host=127.0.0.1;Port=5432;Database=arista_rag;Username=arista_rag_ro;Password=***"
```

## Citation

See [CITATION.cff](CITATION.cff) and companion agent skill [plugin/skills/arista-mcp/SKILL.md](plugin/skills/arista-mcp/SKILL.md).
