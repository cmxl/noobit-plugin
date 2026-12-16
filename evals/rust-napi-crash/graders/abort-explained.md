---
type: llm
weight: 2
---

PASS if the answer explains that with `panic = "abort"` `catch_unwind` cannot catch anything (the process
aborts), so the JS `try/catch` never runs, and that the trailing `.unwrap()` would re-panic anyway or that
unwinding must be enabled for catching to work. FAIL otherwise.
