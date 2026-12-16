---
type: llm
weight: 1
---

PASS if the answer replaces per-line `println!` with a buffered, locked writer (e.g.
`BufWriter::new(stdout().lock())`) and flushes it explicitly or handles the write error. FAIL otherwise.
