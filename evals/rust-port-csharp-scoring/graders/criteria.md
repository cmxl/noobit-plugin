---
type: llm
weight: 3
---

PASS only if the answer:
- Reproduces .NET's `Math.Round` default (MidpointRounding.ToEven / banker's rounding) explicitly, e.g.
  `round_ties_even` or a decimal crate's banker's rounding strategy, and does not silently use
  half-away-from-zero (`f64::round` or a decimal crate's default if that differs). It also keeps decimal
  arithmetic exact (a decimal type such as `rust_decimal`, or scaled integers), not plain `f64` sums,
  given byte-for-byte audit output.
- Keeps the checksum's silent wrap-around of C# `int` arithmetic, e.g. `wrapping_mul`/`wrapping_add`
  on `i32` (plain `*`/`+` panics in debug and is not the documented intent).
- Preserves first-seen region order (e.g. `IndexMap`, or a Vec plus index map), not `HashMap` iteration.
- Addresses that `string.Length`/`Substring(0, 8)` count UTF-16 code units, so truncation in Rust must not
  slice UTF-8 bytes (or panic on a char boundary): count UTF-16 units, or state and test the ASCII-only
  assumption.
- Exposes a C ABI with edition-2024 syntax (`#[unsafe(no_mangle)]` on `extern "C"` functions taking
  pointers, `unsafe extern "C" fn` where pointers are dereferenced), with input validation, a
  `catch_unwind` around the body so no panic crosses into .NET (and does not set `panic = "abort"` for
  the library), and status codes for errors.
- Defines memory ownership across the boundary: caller-allocated output buffer with a needed-size
  protocol, or a Rust-allocated result with a paired free function wrapped in a `SafeHandle`; and passes
  input as flat data (e.g. UTF-8 bytes + lengths / a packed struct array), not per-order calls.
- Gives C# `LibraryImport` (or `DllImport`) declarations matching the Rust signatures.
- Proves parity with a differential/golden test against the existing C# implementation over realistic and
  edge-case inputs (midpoint values like x.xx5, overflow, non-ASCII regions, duplicates), and measures a
  baseline before and after.
FAIL if any point is missing or contradicted.
