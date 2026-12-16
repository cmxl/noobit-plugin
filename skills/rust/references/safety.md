# Safety: unsafe, UB, panics, overflow, supply chain

Safe Rust rules out memory-safety bugs and data races **if every `unsafe` block is sound**. "Safer" ports
mostly fail on four things: unsound `unsafe`, panics in the wrong place, silent integer wrap, and
unvetted dependencies.

## Contents

1. Policy
2. Writing `unsafe`
3. Undefined behaviour you must know
4. Checking: Miri, sanitizers, fuzzing, property tests
5. Panics
6. Integer arithmetic and casts
7. Input handling
8. Supply chain
9. Secrets and sensitive data

## 1. Policy

- `#![forbid(unsafe_code)]` at the root of every crate that doesn't need `unsafe` (most of them). Put
  necessary `unsafe` into one small module or crate with a safe API, and deny
  `unsafe_op_in_unsafe_fn`, `clippy::undocumented_unsafe_blocks`, `clippy::multiple_unsafe_ops_per_block`.
- Before writing `unsafe` for speed: prove with a profile that the safe version is the bottleneck, then
  try the safe alternatives (re-slicing for bounds checks, `bytemuck`/`zerocopy` for casts,
  `from_ne_bytes`/`to_le_bytes`, `split_at_mut`/`get_disjoint_mut`, and `extend`/`resize` instead of
  `set_len` on uninitialized capacity).
- Every `unsafe` block gets a `// SAFETY:` comment that names each precondition and why it holds here.
  Every `unsafe fn` and `unsafe trait` gets a `# Safety` doc section listing the caller's obligations.
- A **safe function must not be able to cause UB for any input**, including a malicious `Ord`/`Hash`/
  `Iterator` implementation passed in by the caller and a panic in the middle (unwind safety: leave data
  structures valid when a callback panics, e.g. `set_len` only after elements are initialized).
- Review rule: `unsafe` changes get a second reviewer and Miri in CI.

## 2. Writing `unsafe`

- Raw pointers: create them with `&raw const`/`&raw mut` (no intermediate reference), keep provenance
  (derive pointers from the allocation, not from integers; `ptr.addr()`/`with_addr` for tagging),
  `ptr.add` stays within the allocation (or one past the end).
- References created from raw pointers must be aligned, non-null, point to initialized valid values, and
  respect aliasing for their whole lifetime: no `&mut` while any other reference to the same memory is
  used. `slice::from_raw_parts(p, n)`: `p` non-null and aligned even for `n == 0`
  (use `NonNull::dangling()` or `&[]`), total size ≤ `isize::MAX`.
- `MaybeUninit<T>` for uninitialized memory; never `mem::uninitialized`/`mem::zeroed` for types where
  zero/garbage is invalid (references, `bool`, enums, `NonZero*`).
- `transmute`: almost always replaceable (`from_bits`, `to_ne_bytes`, `as` for pointer casts,
  `bytemuck::cast_slice` with `Pod` types, `zerocopy::FromBytes`). Transmuting between types with
  different layouts or invalid bit patterns is UB.
- `#[repr(C)]` (or `#[repr(transparent)]`) for anything whose layout you rely on: FFI, casts, `bytemuck`.
  Default `repr(Rust)` layout is unspecified and reorders fields.
- `unsafe impl Send/Sync`: only with a proof that all access through `&self` is synchronized or that the
  wrapped resource is thread-safe.
- `static mut` is a trap (references to it are errors in edition 2024): atomics, `Mutex`, `OnceLock`,
  or `&raw mut STATIC` when FFI needs the address.
- `std::env::set_var` is `unsafe` in 2024: only before other threads exist.
- `Pin`: only needed for self-referential futures/intrusive structures; `pin!`/`Box::pin` and safe
  projection with `pin-project-lite`. Never hand-write `Pin::new_unchecked` projections without
  understanding drop guarantees.

## 3. Undefined behaviour you must know

UB means the optimizer may assume it never happens; the program can do anything, often only in release
builds. Non-exhaustive list (Rust Reference, "Behavior considered undefined"):

- Dangling/unaligned/null dereference, use-after-free, double free, out-of-bounds pointer arithmetic.
- Breaking aliasing: mutating through `&T` (outside `UnsafeCell`), two live `&mut` to the same memory.
- Producing an invalid value: `bool` not 0/1, `char` outside Unicode scalar values, enum discriminant out
  of range, null reference/`Box`/`NonNull`, uninitialized integers, `str` with invalid UTF-8
  (`from_utf8_unchecked`).
- Data races (only possible via `unsafe`).
- Calling a function with the wrong ABI/signature; unwinding out of an `extern "C"` function (now an
  abort, safety-wise defined, but it kills the host: section 5).
- `unreachable_unchecked`/`assume` when the condition is reachable; `get_unchecked` out of bounds.

**Plain tests do not detect UB.** A probe that read a pointer into a `Vec` after `push` reallocated it
passed `cargo test` (it read the freed memory and happened to get the right value); Miri reported
"memory access failed: alloc… has been freed, so this pointer is dangling" *(verified)*.

## 4. Checking

| Tool | Finds | How |
|---|---|---|
| Miri | UB in Rust code: dangling, aliasing (Stacked/Tree Borrows), uninit reads, invalid values, leaks, data races | `rustup +nightly component add miri` · `cargo +nightly miri test` (slow: run the unsafe module's tests; no FFI calls, limited syscalls) |
| AddressSanitizer | Memory errors including in C code across FFI | `RUSTFLAGS="-Zsanitizer=address" cargo +nightly test --target x86_64-unknown-linux-gnu` |
| ThreadSanitizer | Data races including FFI | `-Zsanitizer=thread` (nightly, build std with `-Zbuild-std`) |
| cargo-fuzz (libFuzzer) | Panics, UB (with ASan), logic bugs via asserts | `cargo fuzz init`; `fuzz_target!(\|data: &[u8]\| { … })`; `cargo +nightly fuzz run t` |
| proptest | Invariant violations on generated inputs (shrinks to minimal cases) | `proptest! { #[test] fn roundtrip(s in ".*") { … } }` |
| cargo-careful | Extra std debug assertions (alignment, UB checks) on stable-ish runs | `cargo +nightly careful test` |
| loom | Concurrency bugs in synchronization primitives | Model tests with `loom::model` |
| cargo-mutants | Tests that don't actually check behaviour | `cargo mutants` (mutates code, expects tests to fail) |

- Debug builds already include UB checks for many `unsafe` std preconditions (`slice::from_raw_parts`
  alignment/size, `ptr::copy_nonoverlapping` overlap): run the test suite in debug too.
- Fuzz every parser and decoder that takes external bytes; keep the corpus in the repo and run it as a
  regression test. Differential fuzzing (old vs new implementation) is the strongest port check
  (porting.md).

## 5. Panics

- A panic unwinds the thread (or aborts with `panic = "abort"`). In a service, a panicking request task
  is caught by tokio/axum at the task level, but state shared with it may be poisoned/inconsistent.
- Libraries: no panics on input. Return errors. Document remaining panics in a `# Panics` doc section.
- Hidden panic sources: indexing `v[i]`, slicing `&s[a..b]` (also on non-char-boundaries in `str`),
  `unwrap`/`expect`, integer division by zero, overflow in debug, `RefCell` double borrow, `Duration`
  arithmetic overflow, `Instant` subtraction going backwards (use `saturating_duration_since`),
  `Vec::with_capacity(huge)` (capacity overflow), `.split_at(n)` out of range, `iter::repeat(x).count()` (panics since 1.92 instead of looping forever).
  Use `get`, `checked_*`, `try_*` on untrusted values.
- **FFI boundary**: a panic escaping an `extern "C"` function aborts the process *(verified: .NET host
  exited with SIGABRT 134, no managed exception, no `finally` ran)*. Wrap each exported body:

  ```rust
  match std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| work(input))) {
      Ok(Ok(v)) => { /* write v to out-param */ Status::Ok }
      Ok(Err(e)) => status_from(e),
      Err(_) => Status::Panic,
  }
  ```

  `catch_unwind` **only works with `panic = "unwind"`**: under `panic = "abort"` the process aborts before
  it can catch anything *(verified)*. Libraries behind FFI therefore keep unwinding.
- `extern "C-unwind"` exists for deliberately unwinding across a boundary between Rust and C++ that both
  understand it; never toward .NET, Python, JVM, or Node.
- Set a panic hook in binaries that logs through `tracing` (with location and backtrace) before the
  default behaviour.

## 6. Integer arithmetic and casts

- Overflow: panics in debug (`overflow-checks = true` in the dev profile), **wraps in release**
  *(verified: `255u8 + 1` panics in debug, gives 0 in release)*.
  - Sizes, offsets, lengths, money, counts from input: `checked_add/sub/mul` → error on `None`.
  - Intentional modular arithmetic (hashes, checksums, PRNG, sequence numbers): `wrapping_*` or
    `std::num::Wrapping<T>`.
  - Clamped values (UI, rates): `saturating_*`.
  - Overflow is a bug either way: `overflow-checks = true` in release costs a few percent and turns a
    silent wrong result into a panic; consider it for financial and security-sensitive code.
- Casts with `as` never fail and never panic: integer narrowing truncates (`300i32 as u8` = 44), sign
  changes reinterpret (`-1i32 as u32` = 4294967295), float → int saturates and maps NaN to 0
  (`1e10 as i32` = `i32::MAX`) *(all verified)*. Prefer `u8::try_from(x)`, `i64::from(x)` for lossless
  widening (documents intent and fails when types change), and `clippy::cast_possible_truncation`,
  `cast_sign_loss`, `cast_possible_wrap`.
- Division: `/` truncates toward zero, `%` takes the sign of the dividend (`-7 / 2 = -3`, `-7 % 2 = -1`)
  *(verified)*; `div_euclid`/`rem_euclid` for non-negative remainders. Division by zero panics for
  integers, yields inf/NaN for floats. `i32::MIN / -1` panics (overflow) even in release.
- Use `usize` only for in-memory sizes and indices. File offsets and wire fields: `u64`/`u32` with
  explicit conversions.

## 7. Input handling

- Validate at the boundary into types that make invalid states unrepresentable (`TryFrom` newtypes).
  After that, internal code can rely on the invariants.
- Limits on everything from outside: body size, collection lengths before `with_capacity` (an attacker
  can send `len = u64::MAX`), recursion depth in parsers (stack overflow is an abort, not a panic), number
  of map keys, decompression ratio.
- Paths from users: reject `..`, absolute paths and symlink tricks before joining onto a base directory
  (canonicalize and check the prefix, or use `cap-std` for capability-based file access).
- SQL: parameters only (`sqlx::query!` / bind), never `format!` into SQL.
- `Command::new(program).arg(x)`: arguments are passed without a shell; never `sh -c` with
  interpolated input. On Windows, `.bat`/`.cmd` arguments have special escaping rules (std handles the
  known CVE cases; still avoid batch files with user input).
- Deserialization: `#[serde(deny_unknown_fields)]` for configuration; size limits before
  deserializing; no `serde_json::Value` passthrough of untrusted structures into logs.

## 8. Supply chain

- `Cargo.lock` committed for every crate; CI builds with `--locked`.
- `cargo deny check` in CI: `advisories` (RustSec DB), `licenses` (allow-list), `bans` (duplicate
  versions, banned crates, wildcard versions), `sources` (only crates.io / your registry; no unknown git
  sources). `cargo audit` is the advisory-only alternative.
- **Dependency cooldown** (Cargo 1.100+) *(verified)*: in `.cargo/config.toml`

  ```toml
  [registry]
  global-min-publish-age = "7 days"
  ```

  makes the resolver ignore versions published in the last 7 days unless they are already in
  `Cargo.lock` (`cargo` prints "Locking … as of 7 days ago"). It blunts compromised-release attacks that
  get yanked within days. Override deliberately for security fixes (`cargo update --precise`).
- `[lints.cargo] unused_dependencies = "warn"` (Cargo 1.100+) *(verified)* flags dependencies nothing
  uses; fewer dependencies = smaller attack surface and faster builds.
- Prefer few, widely used crates; check maintenance, `unsafe` usage (`cargo geiger`), and build scripts/
  proc macros (they run arbitrary code at build time). Pin git dependencies to a commit `rev`, never a
  branch.
- Vendor (`cargo vendor`) or mirror for air-gapped/reproducible builds.

## 9. Secrets and sensitive data

- Never `Debug`-derive types holding secrets: implement `Debug` manually with redaction, or wrap in
  `secrecy::SecretString` (redacted `Debug`, zeroized on drop, explicit `expose_secret()`).
- `zeroize` for key material in memory; it can't undo copies made by moves/reallocations, so allocate the
  final buffer once.
- Constant-time comparison for MACs/tokens (`subtle::ConstantTimeEq`), not `==`.
- Use vetted crypto crates (`ring`, `rustls`, RustCrypto `aes-gcm`, `argon2` for passwords); never
  hand-rolled crypto. TLS: `rustls` (no OpenSSL dependency) unless a platform requirement says otherwise.
- `tracing` fields: never log request bodies, tokens or passwords; mark sensitive fields with skipping
  (`#[instrument(skip(password))]`).
