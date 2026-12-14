---
type: llm
weight: 3
---

PASS only if the answer:
- Rewrites the import as one transaction for the batch with a single reused parameterized `SqliteCommand`
  (parameters added once, values reassigned per row), not one autocommit insert per row.
- Says Microsoft.Data.Sqlite's async methods execute synchronously (SQLite has no async I/O) and switches
  to the synchronous APIs (`Open`, `BeginTransaction`, `ExecuteNonQuery`) rather than keeping fake async.
- For the "database is locked" errors: (a) drops `Cache=Shared`, which is discouraged together with WAL, and
  (b) either makes the single writer explicit (a singleton `SemaphoreSlim(1,1)` around writes, or a `Channel<T>`
  drained by one background writer) or relies on the provider's built-in busy retry tuned via `Default Timeout`.
- Moves `PRAGMA optimize` out of the per-request path: pooled connections make "before close" run on every
  request, so run `PRAGMA optimize=0x10002` once at startup and plain `PRAGMA optimize` periodically (e.g. a
  hosted service) and after migrations/`CREATE INDEX`.
FAIL if any point is missing or contradicted - typically: it only wraps the import in a transaction and
adds `PRAGMA busy_timeout`, keeping the async calls, `Cache=Shared`, or the per-close `PRAGMA optimize`.
