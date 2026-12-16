---
type: llm
weight: 2
---

PASS if the answer explains the flagged diffs: `HashMap` iteration order is random per process and the
sort keeps that order for equal counts, so ties differ between runs; and it fixes this with a
deterministic tie-breaker (e.g. count descending, then word, or Python's first-seen order). FAIL otherwise.
