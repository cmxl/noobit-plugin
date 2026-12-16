---
type: llm
weight: 2
---

PASS if the answer proves parity with a differential or golden test against the existing C# method over
realistic and edge-case inputs (e.g. midpoint values, overflow, non-ASCII regions, duplicates), and
says to benchmark the existing C# method (e.g. BenchmarkDotNet) so the port's gain is measured, not
assumed. FAIL if either the parity test or the benchmark is missing.
