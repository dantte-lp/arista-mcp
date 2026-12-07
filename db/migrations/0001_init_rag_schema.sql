-- Migration 0001: PostgreSQL 18.7 + pgvector 0.8.7 Vendor RAG Schema (halfvec 512d MRL)
-- Shared Arctic-Embed-L-v2.0 @ 512d MRL, native uuidv7(), bilingual FTS GIN, and RLS.

CREATE EXTENSION IF NOT EXISTS vector;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS unaccent;
CREATE EXTENSION IF NOT EXISTS pgcrypto;

CREATE TABLE IF NOT EXISTS rag_documents (
    id              uuid PRIMARY KEY DEFAULT uuidv7(),
    tenant_id       text NOT NULL CHECK (length(trim(tenant_id)) > 0),
    document_id     text NOT NULL,
    slug            text NOT NULL,
    title           text NOT NULL,
    url             text NOT NULL DEFAULT '',
    category        text NOT NULL DEFAULT 'general',
    product         text NOT NULL DEFAULT '',
    version         text NOT NULL DEFAULT '',
    doc_type        text NOT NULL DEFAULT '',
    kb_number       integer NULL,
    tags_json       jsonb NOT NULL DEFAULT '[]'::jsonb,
    pages           integer NOT NULL DEFAULT 0 CHECK (pages >= 0),
    section_count   integer NOT NULL DEFAULT 0 CHECK (section_count >= 0),
    chunk_count     integer NOT NULL DEFAULT 0 CHECK (chunk_count >= 0),
    content_sha256  text NOT NULL CHECK (length(content_sha256) = 64),
    ingested_at     timestamptz NOT NULL DEFAULT now(),
    UNIQUE (tenant_id, document_id)
);

CREATE TABLE IF NOT EXISTS rag_chunks (
    id               uuid PRIMARY KEY DEFAULT uuidv7(),
    tenant_id        text NOT NULL CHECK (length(trim(tenant_id)) > 0),
    chunk_id         text NOT NULL,
    document_id      text NOT NULL,
    chunk_index      integer NOT NULL CHECK (chunk_index >= 0),
    section_title    text NOT NULL DEFAULT '',
    page_start       integer NOT NULL CHECK (page_start >= 1),
    page_end         integer NOT NULL CHECK (page_end >= page_start),
    char_count       integer NOT NULL CHECK (char_count >= 1),
    word_count       integer NOT NULL CHECK (word_count >= 1),
    text_sha256      text NOT NULL CHECK (length(text_sha256) = 64),
    content          text NOT NULL,
    fts_tsv          tsvector GENERATED ALWAYS AS (
        setweight(to_tsvector('simple', coalesce(section_title, '')), 'A') ||
        setweight(to_tsvector('english', coalesce(content, '')), 'B') ||
        setweight(to_tsvector('russian', coalesce(content, '')), 'B')
    ) STORED,
    embedding_fp16   halfvec(512) NOT NULL,
    created_at       timestamptz NOT NULL DEFAULT now(),
    UNIQUE (tenant_id, chunk_id),
    FOREIGN KEY (tenant_id, document_id)
        REFERENCES rag_documents (tenant_id, document_id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS rag_corpus_snapshots (
    id                        uuid PRIMARY KEY DEFAULT uuidv7(),
    tenant_id                 text NOT NULL CHECK (length(trim(tenant_id)) > 0),
    model_id                  text NOT NULL,
    dimension                 integer NOT NULL CHECK (dimension > 0),
    pooling                   text NOT NULL,
    query_prefix              text NOT NULL DEFAULT '',
    doc_count                 integer NOT NULL CHECK (doc_count >= 0),
    chunk_count               integer NOT NULL CHECK (chunk_count >= 0),
    chunk_merkle_root_sha256  text NOT NULL CHECK (length(chunk_merkle_root_sha256) = 64),
    vector_merkle_root_sha256 text NOT NULL CHECK (length(vector_merkle_root_sha256) = 64),
    created_at                timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS idx_rag_documents_tenant_cat_prod_ver
    ON rag_documents (tenant_id, category, product, version);
CREATE INDEX IF NOT EXISTS idx_rag_documents_tenant_kb
    ON rag_documents (tenant_id, kb_number) WHERE kb_number IS NOT NULL;
CREATE INDEX IF NOT EXISTS idx_rag_chunks_tenant_doc_idx
    ON rag_chunks (tenant_id, document_id, chunk_index);
CREATE INDEX IF NOT EXISTS idx_rag_chunks_tenant_doc_sec
    ON rag_chunks (tenant_id, document_id, section_title);

ALTER TABLE rag_documents ENABLE ROW LEVEL SECURITY;
ALTER TABLE rag_chunks ENABLE ROW LEVEL SECURITY;
ALTER TABLE rag_corpus_snapshots ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS rag_documents_tenant_isolation ON rag_documents;
CREATE POLICY rag_documents_tenant_isolation ON rag_documents
    USING (
        current_setting('app.tenant_id', true) IS NULL
        OR current_setting('app.tenant_id', true) = ''
        OR tenant_id = current_setting('app.tenant_id', true)
    );

DROP POLICY IF EXISTS rag_chunks_tenant_isolation ON rag_chunks;
CREATE POLICY rag_chunks_tenant_isolation ON rag_chunks
    USING (
        current_setting('app.tenant_id', true) IS NULL
        OR current_setting('app.tenant_id', true) = ''
        OR tenant_id = current_setting('app.tenant_id', true)
    );

DROP POLICY IF EXISTS rag_corpus_snapshots_tenant_isolation ON rag_corpus_snapshots;
CREATE POLICY rag_corpus_snapshots_tenant_isolation ON rag_corpus_snapshots
    USING (
        current_setting('app.tenant_id', true) IS NULL
        OR current_setting('app.tenant_id', true) = ''
        OR tenant_id = current_setting('app.tenant_id', true)
    );
