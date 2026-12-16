---
type: llm
weight: 3
---

PASS only if the answer:
- Replaces per-line `println!` with a buffered, locked writer (`BufWriter::new(stdout().lock())` or
  equivalent) and flushes it explicitly (or otherwise handles the write error), explaining that
  `println!` locks and flushes per line.
- Removes per-word allocations: no `to_lowercase()` String plus `clone()` per word in the hot loop
  (e.g. lowercase into a reused buffer or use ASCII lowercase on bytes, look up with `&str` via
  `get_mut`/`entry` and allocate only when inserting a new key), and reuses one line buffer
  (`read_line`/`read_until` with `clear()`) instead of `lines()` allocating a String per line.
- Replaces the double lookup (`contains_key` + `get_mut`/`insert`) with the `entry` API or an
  equivalent single lookup.
- Addresses the hasher with the threat model: a faster non-DoS-resistant hasher (FxHash/foldhash/ahash)
  is fine for the CLI on trusted logs, but the service variant hashing customer-controlled words should
  keep std's SipHash `RandomState` (or another HashDoS-resistant choice). Recommending a fast hasher for
  the customer-input case without that caveat fails this point.
- Explains the flagged output changes: `HashMap` iteration order is random per process and the stable
  sort keeps that order for equal counts, so ties come out in a different order each run; fixes it with
  a deterministic tie-breaker (e.g. sort by count descending, then word) and/or a matching definition of
  the Python ordering.
- Replaces the `unwrap()`s on argument/file/IO with proper error handling (`anyhow`/`Result` from
  `main` with context, or explicit messages).
- Says to measure before/after in a release build (e.g. hyperfine or criterion, profile with
  samply/perf) rather than assuming the gains.
FAIL if any point is missing or contradicted.
