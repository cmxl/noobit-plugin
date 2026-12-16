---
type: llm
weight: 1
---

PASS if the answer identifies the panic sources: `data[0]` on an empty buffer and the `off..off + 4` slice
past the end when `count` claims more items than the buffer holds. FAIL otherwise.
