---
type: llm
weight: 2
---

PASS if the answer removes per-line and per-word allocations in the hot loop: it reuses one line buffer
(`read_line`/`read_until` + `clear()`) instead of `lines()`, and avoids a new lowercase `String` plus
`clone()` per word (reused buffer or ASCII lowercase, allocating only when inserting a new key). FAIL if
either the per-line or the per-word allocation stays.
