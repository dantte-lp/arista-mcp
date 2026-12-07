-- Repair single-slash HTTP(S) URLs and clear non-public file:// or repo:// links.
-- Idempotent: safe to run multiple times.
BEGIN;

UPDATE rag_documents
SET url = regexp_replace(url, '^(https?):/([^/])', '\1://\2', 'i')
WHERE url ~* '^https?:/[^/]';

UPDATE rag_documents
SET url = ''
WHERE url != ''
  AND url !~* '^https?://[^/]';

COMMIT;

ANALYZE rag_documents;
