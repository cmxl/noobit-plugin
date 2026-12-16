---
type: llm
weight: 1
---

PASS if the checksum keeps C#'s silent `int` wrap-around, e.g. `wrapping_mul`/`wrapping_add` on `i32`
(or keeps the checksum on the C# side unchanged). FAIL if it uses plain `*`/`+` on the Rust side without
saying it wraps.
