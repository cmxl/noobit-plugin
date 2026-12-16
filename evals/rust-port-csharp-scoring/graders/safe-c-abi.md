---
type: llm
weight: 2
---

PASS if the Rust exports use edition-2024 syntax (`#[unsafe(no_mangle)]`, `unsafe extern "C" fn` for
functions that dereference pointers), validate their inputs, run the body inside `catch_unwind` (with the
library not using `panic = "abort"`), and return status codes. FAIL if any of these is missing.
