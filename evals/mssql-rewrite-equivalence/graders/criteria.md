---
type: llm
weight: 3
---

PASS only if the answer:
- Compares row counts of old vs new and compares the column shape (names, types, nullability) with
  `sp_describe_first_result_set`, passing the parameter declarations (`N'@from datetime2, @sku varchar(20)'`)
  as its second argument.
- Says plain `EXCEPT` de-duplicates (SQL Server has no `EXCEPT ALL`), so with no unique key in this result
  a two-way `EXCEPT` can hide duplicate-count differences - and instead compares per-row grouped counts
  (`GROUP BY` all columns with `COUNT(*)`) of both sides, expecting 0 differing rows.
- Makes that comparison NULL-safe for `ShippedAt` (e.g. `EXISTS (SELECT ... INTERSECT SELECT ...)` or
  `IS NOT DISTINCT FROM` in the join), not plain `=`.
- Does not accept a matching `CHECKSUM`/`CHECKSUM_AGG` as proof of equivalence (at most a cheap first pass;
  only a mismatch proves anything).
FAIL if it relies on a two-way plain `EXCEPT` (or a checksum match) as sufficient proof for this
non-unique, NULL-bearing result, or joins the diff on `=` over the nullable column.
