---
type: llm
weight: 1
---

PASS if the answer mentions napi-rs's `#[napi(catch_unwind)]` (or a `catch_unwind` that maps the panic to
an error, with `panic = "unwind"`) as a safety net for remaining bugs, not as the primary fix, and does
not claim napi-rs converts panics to JS exceptions without that attribute. FAIL otherwise.
