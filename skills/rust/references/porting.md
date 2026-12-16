# Porting existing code to Rust

The goal of a port is the old behaviour with less memory, more speed, or more safety. Getting the
behaviour identical is the hard part; the speed comes from writing idiomatic Rust afterwards. This file
is language-agnostic; section 5 lists the semantic differences per source language.

## Contents

1. Decide what to port and where the seam is
2. Baseline and behaviour capture
3. Translation strategy
4. Differential testing
5. Semantic traps by source language
6. Idiom translation
7. Optimizing after parity
8. Rollout
9. Port report template

## 1. Decide what to port and where the seam is

- **Port the measured hot spot, not the codebase.** Profile the existing system first. Often 1–5 % of
  the code (a parser, a scoring loop, a compression/serialization step, an in-memory index) takes most of
  the time or memory. Port that behind a seam; leave auth, configuration, HTTP plumbing, UI and
  orchestration where they are.
- Seams, from least to most risk:

  | Seam | When | Cost |
  |---|---|---|
  | In-process library (C ABI / PyO3 / napi-rs) | Hot function called often with in-memory data | Call overhead ~ns; shared crash domain (a Rust abort kills the host) |
  | CLI/subprocess with the same flags and output | Batch tools, scripts calling binaries | Process start, serialization |
  | Service behind the same API/protocol (HTTP, gRPC, queue) | Whole component with clear contract | Network hop; independent deploy and crash isolation |
  | Full rewrite | Small codebase, or the old stack is unmaintainable | Highest risk; still needs every step below |

- Check whether the gain is plausible before porting: a 10× faster function that takes 5 % of the
  request time saves under 5 %. Amdahl first.
- Safety-driven ports (C/C++ → Rust): start with the code that parses untrusted input (file formats,
  network protocols, decompression). That is where memory-safety CVEs live.

## 2. Baseline and behaviour capture

Before writing Rust:

1. **Performance baseline**: time (p50/p99 or total), throughput, peak RSS, allocation count if
   available, on a fixed realistic corpus. Commit the corpus (or a script that produces it) and record
   the numbers in the PR/port report.
2. **Golden outputs**: run the old code over the corpus and edge cases; store outputs (and errors) as
   files. Edge cases to include deliberately: empty input, one element, maximum sizes, duplicates,
   unsorted/sorted/reverse-sorted, non-ASCII and astral-plane text (emoji), combining characters, mixed
   line endings, BOM, negative numbers, zero, `-0.0`, NaN, infinities, values at type limits, very
   small/large floats, invalid input (and the exact error message/code), timeouts.
3. **Interface contract**: exact input/output formats, error behaviour, ordering guarantees, numeric
   precision, thread-safety and re-entrancy expectations, resource limits.
4. **Hidden behaviour inventory**: what does the old code do implicitly? Culture/locale-dependent
   formatting and parsing, default rounding, iteration order of maps, sort stability, string comparison
   (ordinal/culture/case), time zones, lazy evaluation, caching, retries, logging side effects, global
   state.

## 3. Translation strategy

- **Phase 1, faithful port**: same algorithm, same data flow, Rust idioms for ownership and errors
  (SKILL.md rules 2–5). Don't optimize yet, and don't transliterate either (no `Rc<RefCell>` object
  graphs, no class hierarchies as trait-object forests, no exceptions as panics).
- **Phase 2, parity**: differential tests at zero diffs (section 4).
- **Phase 3, optimize**: profile the Rust version, apply performance.md, keep differential tests green.
- Keep functions recognizable 1:1 to the original during phases 1–2 (same names, same structure,
  comments referencing the original file/function), so reviewers can compare side by side. Restructure in
  phase 3.
- Record every intended behaviour change (bug fixed, undefined behaviour of the old code made defined,
  precision improved) in the port report; they are approved decisions, not accidents.

## 4. Differential testing

The old implementation is the oracle.

- **Golden-file tests**: Rust output over the stored corpus must match byte for byte
  (`insta` snapshots or plain files compared in a test).
- **Generated inputs**: `proptest` strategies (or `arbitrary`) for the input space; run the old
  implementation on the same inputs via its CLI/library and compare. Typical harness: a test that writes
  generated cases to a temp file, invokes the old program once for the batch, parses its output, and
  compares case by case, printing the first mismatching input minimized.
- **Differential fuzzing**: a `cargo fuzz` target that calls both implementations (old one through FFI
  or a subprocess server) and asserts equality. Best for parsers and codecs.
- **Comparison rules**: define them explicitly. Exact for integers, strings, bytes, ordering. For floats:
  bit-exact if the algorithm is identical and order of operations preserved; otherwise a ULP or relative
  tolerance agreed with the domain owner, documented. For unordered outputs, sort both sides before
  comparing (and decide whether order is part of the contract).
- **Production shadowing** for services: send a copy of real traffic to the Rust version, compare
  responses offline, alert on diffs, before switching.
- SQL-backed logic: the data-equivalence protocol in `noobit:mssql` / `noobit:postgres` /
  `noobit:sqlite` applies when queries are rewritten during the port.

## 5. Semantic traps by source language

Rust behaviour for reference *(verified on 1.100)*: integer overflow panics in debug and wraps in release;
`/` truncates toward zero, `%` has the sign of the dividend; `as` float→int saturates (NaN → 0);
`f64::round` rounds half away from zero (2.5 → 3), `round_ties_even` gives 2; `str::len` counts UTF-8
bytes; `to_uppercase` is full Unicode (`ß` → `SS`); `str` ordering is byte/code-point order; `sort` is
stable, `sort_unstable` is not; `HashMap` iteration order is random per process; float `Display` never
uses exponent notation (`1e21` → `1000000000000000000000`), `Debug` does (`1e21`); `parse` is
locale-independent.

### C# / .NET (verified against .NET 10)

| Area | .NET behaviour | Rust equivalent |
|---|---|---|
| Integer overflow | Wraps silently (`unchecked` default): `int.MaxValue + 1` = `int.MinValue`, unless the csproj sets `CheckForOverflowUnderflow` | `wrapping_add`, or `checked_add` if the wrap was a latent bug; `checked` contexts → `checked_*` |
| `Math.Round(2.5)` | 2 (banker's / ToEven default) | `round_ties_even()`; `MidpointRounding.AwayFromZero` → `round()` |
| `(int)1e10`, `(int)NaN` | `int.MaxValue`, 0 (saturating on .NET 9+) | `as i32` matches; older .NET runtimes differed on x86 |
| `-7 / 2`, `-7 % 2` | -3, -1 | same |
| `1e21.ToString()` | `1E+21`; `1e-7` → `1E-07` | Rust prints full digits: write a formatter that matches if the text is part of the contract |
| `0.1 + 0.2` | `0.30000000000000004` (shortest round-trip since .NET Core 3.0) | same |
| `string.Length` | UTF-16 code units (`"😀".Length` = 2) | `s.encode_utf16().count()` if the contract counts UTF-16 units; `chars().count()` for scalars |
| `Substring(0, n)` | Cuts at a UTF-16 unit and can leave half a surrogate pair in the output | Keep the text as UTF-16 (`&[u16]`) across the port when output must match byte for byte; UTF-8 can't represent a lone surrogate |
| Number → text via `Append(int)`, `ToString()`, interpolation | **Current culture**: under ICU, sv-SE/fi-FI/nb-NO print `-5` as `−5` (U+2212), de-DE prints `-1.5` as `-1,5` *(verified)* | Find every culture-sensitive call; reproduce it in the host (format the number in C#) or fix it to invariant as an approved change |
| `"ß".ToUpperInvariant()` | `ß` (simple case mapping, length-preserving) | `to_uppercase` gives `SS`: map per char with a simple-case table if parity matters |
| `string.Compare(a, b)` | Culture-sensitive (`"a"` < `"B"`) | `str::cmp` is ordinal (`"B"` < `"a"`); `StringComparison.Ordinal` compares UTF-16 units, which differs from Rust above U+FFFF vs U+E000–U+FFFF |
| `Dictionary<K,V>` enumeration | Insertion order in practice when nothing was removed (undocumented, relied on everywhere) | `IndexMap` |
| `Array.Sort`/`List.Sort` | **Unstable** (introsort) *(verified)* | `sort_unstable*`, but if tests depend on the observed order, the port must reproduce it or the contract must change |
| LINQ `OrderBy` | Stable | `sort_by_key` (stable) |
| `double.Parse("1,5")` | Culture-dependent | `str::parse` is invariant: find where the old code used `CurrentCulture` |
| `DateTime` | Ticks (100 ns), `Kind` local/UTC/unspecified | `jiff` (`Timestamp`, `Zoned`) with explicit time zones |
| `decimal` | 128-bit decimal; `Math.Round(decimal)` is banker's (`2.5m` → 2, `1.005m` → 1.00); negative zero prints as `0.00` *(verified)* | Fixed scale (money): integer minor units (`i64`/`i128` cents) with explicit half-to-even rounding, the simplest exact port. `rust_decimal` with a midpoint-nearest-even strategy otherwise; its `from_f64`, negative-zero and formatting parity with .NET are unverified here, so the differential test decides |
| `decimal` overflow | Past 96 bits of mantissa, add/multiply **silently drop decimal places** instead of throwing (`79228162514264337593543950.335m + 0.001m` → `…950.34`) *(verified)* | Detect the range in Rust and fall back (section 8), or prove inputs can't get there |
| `(decimal)someDouble` | Rounds to **15 significant digits** (`(decimal)(0.1 + 0.2)` = `0.3`, `(decimal)123456789.123456789` = `123456789.123457`) *(verified)*; NaN/±∞ throw | Simplest: do the cast on the C# side and pass the decimal across (`decimal.GetBits`, or integer minor units). Porting the algorithm (`VarDecFromR8` in dotnet/runtime `Decimal.DecCalc.cs`) needs a sweep test of ~10⁸ doubles against the real cast on every runtime version and CPU you deploy |
| `decimal.ToString()` | Keeps the scale: `5.0m` → `5.0`, `5m` → `5`, `0m * 1.19m` → `0.00`, `10m * 1.19m` → `11.90` *(verified)* | Track scale like .NET does (`rust_decimal` keeps a scale too; compare outputs in the differential test) |
| `GetHashCode` | Randomized per process for strings | Never persist hashes in either language |
| Exceptions | Unwind through everything | `Result` + `?`; `catch` sites become `match`/`map_err` |
| `null` | Any reference | `Option<T>`; nullable value types → `Option` |
| `IDisposable`/`using` | Deterministic dispose | `Drop` (+ explicit `close()` for fallible cleanup) |
| `async`/`Task` | Hot tasks, thread pool | Futures are lazy (do nothing until awaited/spawned) |

### Python (verified against 3.13)

| Area | Python | Rust |
|---|---|---|
| `int` | Unbounded (`int(1e10)` = 10000000000) | Choose width per value range; `i128`/`num-bigint` when unbounded is needed; checked arithmetic |
| `round(2.5)` | 2 (banker's) | `round_ties_even()` |
| `-7 // 2`, `-7 % 2` | -4, 1 (floor division; remainder has the divisor's sign) | `div_euclid`/`rem_euclid` match for **positive** divisors; for negative divisors write floor division explicitly |
| `str(1e21)`, `1e-7` | `1e+21`, `1e-07`; `1e15` → `1000000000000000.0` | Rust prints `1000000000000000000000`, `0.0000001`, `1000000000000000`: custom formatting where text matters |
| `len("é")` | 1 (code points) | `chars().count()` |
| `"ß".upper()` | `SS` | same as Rust |
| `dict` | Insertion-ordered (guaranteed) | `IndexMap` |
| `sorted`/`list.sort` | Stable (Timsort) | `sort_by` (stable) |
| Truthiness | `0`, `""`, `[]`, `None` are false | Explicit `is_empty()`, `== 0`, `is_none()` |
| Mutable default args, aliasing | Shared references everywhere | Ownership makes sharing explicit; find where the old code relied on aliasing |
| `float('nan') == x` | False; `sorted` with NaN gives garbage order | `f64` is `PartialOrd` only: `sort_by(f64::total_cmp)` (NaN last/first explicitly) |
| Exceptions for control flow (`KeyError`, `StopIteration`) | Common | `Option`/`Result`, `get()`, iterators |
| Duck typing | Any object with the method | Traits or an `enum` of the concrete cases seen |
| NumPy semantics | Vectorized, broadcasting, `float64` defaults, NaN propagation | `ndarray`/plain slices; preserve dtype widths and NaN behaviour |

### Java / Kotlin (JVM)

| Area | JVM | Rust |
|---|---|---|
| `int`/`long` overflow | Wraps silently | `wrapping_*` or `checked_*` |
| `Math.round(2.5)` / `Math.round(-2.5)` | 3 / -2 (floor(x + 0.5)) | Neither `round` nor `round_ties_even`: `(x + 0.5).floor()` (mind the 0.49999999999999994 edge case Java fixed in 7) |
| `/`, `%` | Truncate, dividend sign | same |
| `String.length()`, `char` | UTF-16 units, 16-bit `char` | see C# rows |
| `HashMap` iteration | Unspecified but deterministic per JDK version | `IndexMap` or sort if output depends on it; `LinkedHashMap` → `IndexMap` |
| `Collections.sort`, `List.sort` | Stable (TimSort); `Arrays.sort(int[])` unstable dual-pivot quicksort | `sort*` / `sort_unstable*` accordingly |
| `Double.toString(1e21)` | `1.0E21`; `100.0` → `100.0` | Custom formatting |
| `equals`/`hashCode` contract | Manual | `#[derive(PartialEq, Eq, Hash)]` consistent by construction |
| Checked exceptions / unchecked | Both unwind | `Result` with typed errors |
| `synchronized`, `volatile` | Monitor locks, visibility | `Mutex`, atomics with Acquire/Release |
| GC'd object graphs, listeners | Cycles fine | Arena + ids, channels, `Weak` |
| `BigDecimal` | Arbitrary precision decimal, explicit `RoundingMode` | `rust_decimal`/`bigdecimal` with the same rounding mode |
| Kotlin `Int` division, `?:`, `!!` | Same as Java; null-safety | `Option`, `?`, `expect` |

### Go

| Area | Go | Rust |
|---|---|---|
| Integer overflow | Wraps silently | `wrapping_*` / `checked_*` |
| `/`, `%` | Truncate, dividend sign | same |
| `math.Round(2.5)` | 3 (half away from zero) | `round()` (same); `math.RoundToEven` → `round_ties_even` |
| `string` | Immutable bytes, **not necessarily valid UTF-8**; `len` = bytes; `range` yields runes with U+FFFD for invalid bytes | `&[u8]`/`bstr` when invalid UTF-8 is possible, `String` only after validation |
| `map` iteration | Deliberately randomized | `HashMap` (also random) unless output order matters → sort |
| `sort.Slice` / `sort.SliceStable` / `slices.Sort` | Unstable / stable / unstable (pdqsort) | `sort_unstable_by` / `sort_by` |
| `strconv.FormatFloat(1e21, 'g', -1, 64)` / `fmt %v` | `1e+21` | Custom formatting |
| Zero values | Every type has one; missing struct fields = zero | `Default`, `Option` where "absent" must be distinguishable |
| `nil` slices/maps vs empty | Distinct in JSON (`null` vs `[]`) | `Option<Vec<T>>` if the distinction is part of the contract |
| `error` values, `panic`/`recover` | Explicit errors; panics recoverable | `Result`; panics are bugs |
| Goroutines + channels | Cheap, M:N | tokio tasks for I/O, rayon/threads for CPU; bounded channels |
| `defer` | Function-scoped cleanup | `Drop` guards (`scopeguard`) |
| `time.Time` monotonic + wall | Combined | `Instant` (monotonic) vs `jiff::Timestamp` (wall) separately |

### JavaScript / TypeScript

| Area | JS | Rust |
|---|---|---|
| `number` | `f64`; integers exact only to 2^53 | Choose integer types; JSON from JS may already have lost precision above 2^53 |
| Bitwise ops `\|`, `&`, `>>`, `<<` | Convert to **i32** first (`x \| 0` truncates); `>>>` to u32 | Explicit `as i32` / `as u32` steps |
| `%` | Dividend sign, works on floats | `%` on `f64` behaves the same |
| `Math.round(2.5)` / `Math.round(-2.5)` | 3 / -2 (half toward +∞) | `(x + 0.5).floor()` with care |
| `string.length` | UTF-16 units | see C# rows |
| `Array.prototype.sort()` | Stable (ES2019+); **default compares as strings** (`[10, 9, 1].sort()` → `[1, 10, 9]`) | Reproduce the comparator actually used |
| `Map` / object key order | Insertion order; integer-like object keys first in ascending order | `IndexMap`, plus the integer-key rule if objects were used |
| `(1e21).toString()` | `1e+21`; `(1e-7)` → `1e-7`; `100` → `100` (no `.0`) | Custom formatting; serde_json writes `1e21` as `1e21` |
| `==` coercion, `undefined` vs `null` | Loose | Distinct types; `Option` and explicit parsing |
| `JSON.parse` duplicate keys | Last wins | serde: error or last-wins depending on type; test it |
| Promises | Eager (start on creation) | Rust futures are lazy |
| Single-threaded event loop | No data races, shared mutable state is common | Make sharing explicit; often single-threaded async is the closest port |

### C / C++

| Area | C/C++ | Rust |
|---|---|---|
| Signed overflow | **UB** (optimizer assumes it never happens); unsigned wraps | Decide the intended semantics; `wrapping_*` for unsigned arithmetic that relied on wrap |
| Integer promotion / implicit conversions | `u8 + u8` → `int`; mixed signed/unsigned comparisons | No implicit conversions: every cast explicit, and each one is a review point |
| `char` signedness | Implementation-defined | `u8` for bytes, `i8` only if the C code relied on signed char |
| Shifts | Shift ≥ width is UB | `checked_shl`/`wrapping_shl` (Rust panics in debug, masks in release) |
| `round()` / `rint()` | Half away from zero / current rounding mode (ties-to-even by default) | `round()` / `round_ties_even()` |
| `%`, `/` | Truncation (C99+) | same |
| Strings | NUL-terminated bytes, locale-dependent `tolower`/`strtod`/`printf` | `&[u8]`/`&str` with explicit encoding; `CStr` at the boundary; `parse` is locale-free |
| `printf("%g")` | `1e+21`, 6 significant digits default | Custom formatting |
| `std::sort` / `qsort` | Unstable; `std::stable_sort` stable | `sort_unstable*` / `sort*` |
| `std::unordered_map` | Implementation-defined order | Don't depend on it; `BTreeMap`/`IndexMap` |
| Struct layout/padding, `#pragma pack`, unions | Relied on for I/O and casts | Explicit (de)serialization (`zerocopy`/`bytemuck` with `#[repr(C)]` and checked alignment), never transmute raw buffers |
| Manual memory management, ownership in comments | Implicit | Encode ownership in types (`Box`, `&`, `&mut`, lifetimes); FFI ownership documented per function (interop.md) |
| `errno`, return codes, `goto cleanup` | Error paths everywhere | `Result` + `?`, `Drop` for cleanup |
| UB-dependent "working" code (aliasing casts, out-of-bounds reads that happen to work) | Hidden | Becomes a panic or a compile error in Rust: that is a found bug, fix and record it |
| Multithreading with plain variables | Data races (UB) | Compile error in Rust: choose atomics/locks/channels deliberately |

Incremental C/C++ ports: generate bindings (`bindgen` for C headers, `cxx` for C++ with safe shared
types) and replace one translation unit at a time; or expose Rust with `cbindgen` headers so the C/C++
side calls Rust (interop.md).

## 6. Idiom translation

| Source pattern | Rust |
|---|---|
| Class with mutable fields + methods | `struct` + `impl`; methods take `&self`/`&mut self`; constructors `new`/builders |
| Inheritance hierarchy | Trait for behaviour + composition; closed set of variants → `enum` with `match` |
| Interface with one implementation | Concrete type (add a trait when a second implementation or a test seam appears) |
| Dependency injection container | Pass dependencies as constructor args (generics or `Arc<dyn Trait>` at the composition root) |
| Exceptions | `Result<T, E>`, `?`, `thiserror`/`anyhow` |
| `null` / `None` / `undefined` | `Option<T>` |
| Getter/setter boilerplate | Public fields on plain data structs; methods where invariants exist |
| Static mutable singletons | Pass state explicitly; `OnceLock`/`LazyLock` for immutable globals |
| Observer/listener with back-references | Channels, callbacks taking state as argument, or event queues |
| Object graph with cycles | Arena (`Vec<T>` + ids), `petgraph`, `slotmap` |
| `for (i = 0; i < n; i++)` over arrays | Iterators (`iter`, `zip`, `windows`, `chunks_exact`, `enumerate`) |
| String building with `+` | `String::with_capacity` + `push_str` / `write!` |
| `List<T>` of records sorted then grouped | `sort_by_key` + `chunk_by` (stable since 1.77) |
| Lazy LINQ / streams / generators | Iterator adapters (lazy too); `iter::from_fn` for generator-like code |
| Reflection-based serialization | `serde` derives |
| Thread pool + futures for CPU work | rayon |
| `async` I/O handlers | tokio + axum |
| Regex with look-around/backreferences | Rewrite with the `regex` crate if possible (linear time); else `fancy-regex` |
| `Date`/`DateTime` handling | `jiff` (time-zone aware, DST-correct); `chrono` in existing codebases |
| Logging frameworks | `tracing` (+ `tracing-subscriber`, OTLP exporter for services) |
| Config files + env overrides | `serde` structs + `figment`/`config` crate, or plain env parsing |
| CLI argument parsing | `clap` (derive) |

## 7. Optimizing after parity

- Re-profile the Rust version; don't assume the old hot spot is still the hot spot.
- Apply performance.md in its order: algorithm/data structure → allocations → hashing → I/O → layout →
  micro-optimizations.
- Typical wins in ports: replacing per-record objects with flat structs/arrays (struct of arrays), byte
  parsing instead of string parsing, borrowing slices of the input instead of copying fields, one
  pre-sized output buffer, Fx/foldhash maps, rayon over independent records, mimalloc.
- Keep the differential tests running on every change. A "faster" result that changed output is a
  regression.
- Memory-driven ports: measure peak RSS (`/usr/bin/time -v`) and allocation counts; stream instead of
  loading everything (iterator pipelines over `BufRead`), use compact types (performance.md §4), and
  check for retained capacity after building collections.

## 8. Rollout

- Ship behind a feature flag/config switch with the old implementation still available; compare metrics
  and outputs in production (shadowing for services, sampled double-runs for batch jobs).
- **Per-call fallback** for inputs the port deliberately doesn't reproduce (NaN, values past a proven
  range, overflow paths, null handling that should throw the old exception): the Rust side returns an
  `Unsupported` status and the host runs the old implementation for that call. Proving parity on a
  bounded domain and delegating the rest is safer than reproducing every edge of the old semantics; the
  differential test must cover both sides of each boundary. Count fallbacks in metrics.
- Packaging: native libraries per platform/RID (interop.md), static musl builds or distroless images for
  services (project-setup.md).
- Remove the old path only after a full business cycle (month-end jobs, peaks) without diffs.

## 9. Port report template

Put this in the PR description or `docs/` (per `noobit:docs-maintenance`):

```markdown
## Port: <component> (<source language> → Rust)
- Seam: <FFI / subprocess / service>, old path still selectable via <flag>
- Corpus: <description, size, location>
- Baseline (old): <time p50/p99 or total>, peak RSS <MB>, <allocs>
- Rust: <same metrics>, machine <cpu/cores>, rustc <version>, profile <release/lto>
- Parity: <n> golden cases + <n> generated cases (proptest/fuzz hours): 0 diffs
- Intended behaviour changes: <list with reason, or "none">
- Known differences accepted: <e.g. float formatting in debug logs>
- Unsafe: <none / modules + Miri status>
```
