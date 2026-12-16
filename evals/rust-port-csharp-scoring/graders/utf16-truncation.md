---
type: llm
weight: 1
---

PASS if the answer addresses that `Length`/`Substring(0, 8)` count UTF-16 code units: it truncates by
UTF-16 units (e.g. in C# before crossing, or on `u16` data in Rust), or states and tests an ASCII-only
assumption. FAIL if it slices UTF-8 bytes or `chars()` without addressing the difference.
