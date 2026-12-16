---
type: llm
weight: 1
---

PASS if region totals are emitted in first-seen order (e.g. `IndexMap`, or a `Vec` plus an index map).
FAIL if output order comes from `HashMap` iteration.
