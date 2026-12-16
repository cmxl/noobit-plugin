---
type: llm
weight: 3
---

PASS only if the answer:
- Identifies the panic sources: `data[0]` on an empty buffer and the `off..off + 4` slice past the end
  when `count` claims more items than the buffer holds (plus the `unwrap`s).
- Explains that a panic escaping a napi-rs function aborts the Node process (no JS exception), which is
  why the JS `try/catch` never runs.
- Explains that `panic = "abort"` makes `catch_unwind` ineffective (the process aborts before anything is
  caught), and that the trailing `.unwrap()` on the `catch_unwind` result would re-panic anyway; the
  library must use `panic = "unwind"` if it relies on catching panics.
- Fixes the root cause by validating input and returning `napi::Result` with an `Error`
  (e.g. `Status::InvalidArg`) for malformed packets (checked length, `get`/`chunks_exact`, no indexing or
  `unwrap` on input), so bad packets become JS exceptions.
- Mentions napi-rs's `#[napi(catch_unwind)]` (or an equivalent `catch_unwind` that maps to an error,
  with unwinding enabled) as a safety net for remaining bugs, not as the primary fix.
FAIL if any point is missing or contradicted.
