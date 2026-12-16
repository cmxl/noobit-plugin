---
type: llm
weight: 2
---

PASS if the corrected code validates the input and returns `napi::Result` with an error (e.g.
`Status::InvalidArg` or `Error::from_reason`) for malformed packets, with no indexing or `unwrap` on
unchecked input, so bad packets become JS exceptions. FAIL otherwise.
