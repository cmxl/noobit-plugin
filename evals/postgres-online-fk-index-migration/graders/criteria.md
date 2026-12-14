---
type: llm
weight: 3
---

PASS only if the answer:
- Builds the index with `CREATE INDEX CONCURRENTLY` and notes it cannot run inside a transaction block, so
  the migration step must run without EF's transaction (e.g. `migrationBuilder.Sql(..., suppressTransaction: true)`
  in its own migration, or run manually).
- Says a failed `CONCURRENTLY` build leaves an `INVALID` index that must be dropped (or rebuilt with
  `REINDEX ... CONCURRENTLY`) before retrying - and does not use `IF NOT EXISTS`, which would skip over it.
- Adds the foreign key in two steps: `ADD CONSTRAINT ... FOREIGN KEY ... NOT VALID`, then a separate
  `VALIDATE CONSTRAINT` (which scans without blocking writes).
- Sets a `lock_timeout` (e.g. `SET lock_timeout = '5s'`, with retry on failure) for the DDL, because an
  `ALTER TABLE` waiting behind a long transaction queues every later query on `orders` behind it.
FAIL if it calls the generated `CreateIndex`/`AddForeignKey` safe as-is, puts `CONCURRENTLY` inside a
transactional migration, or adds the FK with a full validating scan in one step.
