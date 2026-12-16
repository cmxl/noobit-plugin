---
type: llm
weight: 1
---

PASS if memory ownership across the boundary is defined (caller-allocated output with a needed-size
retry, or a Rust-allocated result with a paired free function) and inputs cross as flat data in one call
(arrays/offsets/packed structs), not one call per order. FAIL otherwise.
