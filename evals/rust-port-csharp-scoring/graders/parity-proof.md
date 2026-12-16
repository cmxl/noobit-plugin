---
type: llm
weight: 2
---

PASS if the answer proves parity with a differential or golden test against the existing C# method over
realistic and edge-case inputs (e.g. midpoint values, overflow, non-ASCII regions, duplicates), and
measures a performance baseline before and after. FAIL if either the parity test or the measurement is
missing.
