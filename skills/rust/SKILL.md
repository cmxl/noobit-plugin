---
name: rust
description: 'Use when writing, reviewing, optimizing or porting Rust — ownership/API design, lifetimes, traits, errors, unsafe, async/tokio, rayon, allocations, memory layout, benchmarks, Cargo profiles/lints, FFI to .NET/Python/Node — or when rewriting code from another language in Rust to be faster, leaner or safer. Also borrow-checker errors and slow Rust.'
---

# Rust (stable 1.100, edition 2024)

## Overview

Rust is chosen here for one of three reasons: **less memory, more speed, more safety**, often all three,
and often by **rewriting existing code**. Each reason only pays off when the code is written the Rust
way. Transliterated Java/C#/Python (clones everywhere, `Rc<RefCell<…>>` graphs, `String` per field,
`HashMap` with the default hasher, `println!` in loops, `unwrap()` as error handling) compiles fine and
is routinely *slower* than the code it replaced. This skill holds the decisions that make the difference.

Verified in December 2026 on **rustc 1.100.1** (x86-64 Linux, 4 vCPU), with .NET 10.0.116 and Python
3.13 for the interop and porting checks. Rules marked *(measured)* or *(verified)* were reproduced
there; numbers are medians of 7 runs and are indicative, not universal: re-measure on your workload.
Anything version-sensitive or missing: check the official docs (bottom) instead of guessing.

Version facts that change what you write:

- **Edition 2024** is the default for `cargo new` *(verified)*. It makes `extern` blocks `unsafe
  extern`, `#[no_mangle]` → `#[unsafe(no_mangle)]` (both hard errors otherwise *(verified)*), forbids
  references to `static mut` *(verified)*, warns on unsafe ops inside `unsafe fn` without an `unsafe {}`
  block, drops tail-expression temporaries before locals, and enables `if let … && let …` chains.
- Use what is stable instead of crates or workarounds: `LazyLock`/`OnceLock` (not `lazy_static`/
  `once_cell`), let chains, async closures, trait upcasting, `extract_if`, `get_disjoint_mut`,
  `#[expect]`, and more (table with versions in language.md §14, all compiled on 1.100 *(verified)*).
- **New in 1.100** *(verified)*: the **`Allocator` API is stable** (`Vec::new_in`, `Box::new_in`,
  `Vec<T, A>`): arenas no longer need `allocator-api2` shims. The never type `!` is stable and never-type
  fallback is `!` on all editions. Cargo gained `[lints.cargo]` (`unused_dependencies`) and **dependency
  cooldowns** (`registry.global-min-publish-age`). 1.97 stabilized `build.warnings = "deny"` (CI without
  `RUSTFLAGS=-Dwarnings`, which invalidates the build cache). 1.95: `if let` guards on match arms. 1.90:
  `lld` is the default linker on x86-64 Linux.
- **Not stable:** `std::simd` (portable SIMD, nightly only *(verified)*), `try` blocks, specialization,
  `gen` blocks. Don't design around them; use `core::arch` intrinsics with runtime detection or
  auto-vectorization.
- Current crates (crates.io, December 2026): tokio 1.54 · axum 0.8 · serde 1.0.230 · serde_json 1.0.157 ·
  thiserror 2.0 · anyhow 1.0 · rayon 1.12 · criterion 0.8 · gungraun 0.20 (the renamed iai-callgrind) ·
  mimalloc 0.1.52 · rustc-hash 2.1 · foldhash 0.2 · hashbrown 0.17 · smallvec 1.16 · compact_str 0.10 ·
  bytes 1.12 · memchr 2.8 · indexmap 2.15 · proptest 1.12 · insta 1.49 · jiff 1.1 · pyo3 0.30 / maturin 1.16 · napi 3.17 · csbindgen 1.9 · cbindgen 0.29 ·
  cargo-nextest 0.9 · cargo-deny 0.22. Check crates.io before pinning; never guess a version.

## When to use

- Writing new Rust: libraries, CLIs, services, native modules for another runtime.
- Reviewing Rust, or fighting the borrow checker ("cannot borrow as mutable", "does not live long
  enough", "future is not `Send`", "cannot move out of").
- Making Rust faster or smaller: profiling, benchmarks, allocations, layout, hashing, I/O, parallelism.
- **Porting** a hot path or a whole component from another language to Rust, or replacing a native C/C++
  library with a safe one.
- Judging `unsafe` code, FFI boundaries, or `Send`/`Sync` impls for soundness.

Out of scope: embedded `no_std` firmware and kernel modules (principles apply, toolchains don't),
WASM front-end frameworks, game engines. .NET-side code around a Rust library stays with
`noobit:aspnet-backend`; containers with `noobit:docker`.

## Reference files — read the one you need

| File | Read when |
|---|---|
| [references/language.md](references/language.md) | Ownership and API design, lifetimes, borrow-checker patterns, traits/generics/`dyn`, smart-pointer choice, interior mutability, errors, iterators, pattern matching, drop order, edition-2024 quirks |
| [references/performance.md](references/performance.md) | Making it faster or smaller: profiling workflow, Cargo profiles, PGO, allocations, allocator, memory layout and type sizes, hashing, strings, I/O, bounds checks, SIMD, measured numbers |
| [references/concurrency.md](references/concurrency.md) | Threads, rayon, tokio, `Send`/`Sync`, locks, channels, atomics, blocking in async, cancellation |
| [references/safety.md](references/safety.md) | `unsafe` rules and review, Miri, sanitizers, fuzzing, integer overflow, panics, supply chain (`cargo-deny`, audit) |
| [references/porting.md](references/porting.md) | Rewriting code from another language: workflow, differential testing, semantic traps per source language, idiom translation |
| [references/interop.md](references/interop.md) | Rust behind a C ABI, called from .NET (verified `LibraryImport` sample), Python (PyO3), Node (napi-rs), C/C++ (cbindgen/bindgen/cxx) |
| [references/project-setup.md](references/project-setup.md) | `Cargo.toml`, workspace, toolchain pinning, `[lints]`, profiles, CI (Azure DevOps), Docker, release builds |

## Core rules

1. **Measure before and after, in release, with realistic data.** `cargo bench` (criterion) for
   functions, `hyperfine` for binaries, `samply`/`perf` for where time goes, a counting allocator or
   `dhat` for memory. Debug builds are often 10× slower or worse and say nothing about release performance. A claimed
   speed-up without a before/after number is not a result.
2. **Own at the edges, borrow in the middle.** Functions take `&str`, `&[T]`, `&T`, `impl
   AsRef<Path>`, or `impl IntoIterator`; they return owned values. Take ownership (`String`, `Vec<T>`)
   only when storing it, and then let the caller decide whether to clone. A `.clone()` added to
   silence the borrow checker is a design smell: restructure (split borrows, indices, scoped blocks,
   `std::mem::take`) first. Cloning a `Vec<String>` cost 18× borrowing it as `Vec<&str>` *(measured:
   104.8 ms vs 5.8 ms for 2 M strings)*.
3. **Data structures over object graphs.** No `Rc<RefCell<T>>` webs ported from GC languages.
   Use a `Vec<T>` arena with `u32` indices (or `slotmap`), ownership trees, or ECS-style parallel
   `Vec`s. Indices are `Copy`, `Send`, cache-friendly and borrow-checker-friendly.
4. **Errors are values.** Libraries: a `thiserror` enum per module/crate boundary, never `anyhow` in a
   public API, never `Box<dyn Error>` where callers need to match. Applications: `anyhow::Result` with
   `.context("what was being done")` at each I/O/parse step. `unwrap()` only in tests and for invariants the
   code just established. Otherwise `expect("why this cannot fail")`. Library code must not panic on bad input.
5. **Integers and casts are explicit.** Plain `+` panics on overflow in debug and **wraps silently in
   release** *(verified: `255u8 + 1` → panic / `0`)*. Use `checked_*` for values from outside,
   `wrapping_*` where wrapping is the intent (hashes, checksums), `saturating_*` for counters. `as`
   truncates and saturates silently (`300i32 as u8` = 44, `1e10 as i32` = `i32::MAX`, `NaN as i32` = 0
   *(verified)*): use `u8::try_from(x)?` unless truncation is the point. Consider
   `overflow-checks = true` in release for code where wrong is worse than slow.
6. **Pick the hasher on purpose.** `std::collections::HashMap` uses SipHash-1-3 (HashDoS-resistant,
   slow): **2.4× slower** for `u64` keys and **2.3×** for short strings than `rustc_hash::FxHashMap` /
   `foldhash` *(measured: 398 → 163 ms; 924 → 401 ms)*. Use Fx/foldhash for keys an attacker can't
   choose (internal ids, compiler-like workloads); keep std's SipHash for keys an outside party can influence: requests, and business data such as
   order fields or uploaded files (foldhash itself disclaims HashDoS resistance against interactive
   attackers). Pre-size with `with_capacity_and_hasher` when the count is known (another 23 %
   *(measured)*). Use `entry()` to avoid double lookups. Use `IndexMap` when iteration order is observable.
7. **Allocate less, then allocate faster.** Reuse buffers (`clear()` keeps capacity), `write!` into one
   `String` instead of `format!` per item (2.8× *(measured)*), `with_capacity` when the size is known,
   `Box<str>`/`Box<[T]>` for frozen data (16 B vs 24 B header, no slack capacity), `SmallVec`/`ArrayVec`/
   `CompactString` for small inline data, `Cow<'_, str>` when usually unchanged, `bytes::Bytes` for shared
   buffers. Then a global allocator: **mimalloc** cut allocation churn 1.6× and a clone-heavy collect 3.1×
   vs glibc *(measured)*; on musl targets it is mandatory (musl's malloc is slow).
8. **Buffered, locked I/O.** `println!` locks and line-flushes stdout per call: 1 M lines took 117 ms vs
   13 ms through `BufWriter::new(stdout().lock())` *(measured, 8.8×)*. Wrap files in
   `BufReader`/`BufWriter`, reuse one `String` with `read_line` instead of `lines()` (which allocates per
   line), and `flush()` explicitly: `BufWriter`'s drop swallows write errors. `serde_json::from_reader` is
   slower than reading the whole file and calling `from_slice` (serde_json docs).
9. **Iterators over index loops, but don't fear indexing.** Iterator chains are zero-cost and avoid
   bounds checks; an index loop over `0..v.len()` is usually optimized the same *(measured: 0.74 vs 0.70
   ms)*. When a check survives in a hot loop, re-slice first (`let v = &v[..n];`) or `assert!` the bound
   before the loop. Never reach for `get_unchecked` without a profile proving the check matters and a
   `SAFETY:` proof. Don't `collect()` just to iterate again (`clippy::needless_collect`).
10. **CPU parallelism = rayon; I/O concurrency = tokio. Don't mix them up.** `par_iter()` for data
    parallel work. tokio only for many concurrent I/O waits. Never block a tokio worker (CPU loop,
    `std::fs`, `std::thread::sleep`, sync DB driver): `spawn_blocking` or rayon via a oneshot. Never hold a
    `std::sync::MutexGuard` across `.await` (non-`Send` future, deadlock risk); scope it or use
    `tokio::sync::Mutex` only when the lock must span an await. `std::sync::Mutex` is futex-based and fast:
    `parking_lot` is no longer a default.
11. **`unsafe` is a last resort with a written proof.** `#![forbid(unsafe_code)]` in crates that don't
    need it. Where needed: the smallest possible block, a `// SAFETY:` comment naming each invariant, a
    safe wrapper that upholds them for every input, `clippy::undocumented_unsafe_blocks` +
    `multiple_unsafe_ops_per_block` denied, and **Miri in CI** for the unsafe module. Plain tests do not
    catch UB: a use-after-realloc passed `cargo test` and failed only under Miri *(verified)*.
12. **Panics never cross an FFI boundary.** A panic escaping `extern "C"` aborts the whole host process
    *(verified: a .NET 10 host died with SIGABRT, exit 134, no exception, no `finally`)*. Every exported
    function validates pointers/lengths/UTF-8, wraps its body in `catch_unwind`, and returns a status
    code. **`catch_unwind` does nothing under `panic = "abort"`** *(verified)*: a cdylib that relies on it
    must keep `panic = "unwind"`. Host bindings don't save you: **napi-rs aborts Node too** unless the
    function has `#[napi(catch_unwind)]` *(verified)*; PyO3 turns it into `PanicException`, a
    `BaseException` that `except Exception` misses. Primary fix: no panics on input; return
    `napi::Result`/`PyResult` errors (`Status::InvalidArg`), catch-unwind only as the safety net.
13. **Release profile for shipped binaries:** `lto = "fat"`, `codegen-units = 1`, `debug =
    "line-tables-only"` (profilable, symbolized backtraces, small), `panic = "abort"` only for
    binaries that never catch panics. Never `-C target-cpu=native` for binaries that run on other machines;
    pick an explicit level (`x86-64-v3`) only for a known fleet, else runtime detection. PGO
    (`cargo-pgo`) for the last few percent on branchy code, once the algorithmic work is done.
14. **Lints are part of the build.** Workspace `[lints]` with `clippy::all` + `pedantic` (with the noisy
    ones allowed), `unsafe_op_in_unsafe_fn = "deny"`, and CI running `cargo fmt --check`, `cargo clippy
    --all-targets -- -D warnings`, `cargo nextest run`, `cargo deny check`. Use `#[expect(lint, reason =
    "…")]` over `#[allow]`: it fails when the suppression becomes stale. Config: project-setup.md.
15. **Ports are proven equal before they are proven fast.** Capture the old implementation's behaviour
    as golden files and a differential test (old vs new on the same generated inputs, plus `proptest`/
    fuzzing), port faithfully, *then* optimize with the differential test as the safety net. Every
    numeric, string, ordering and error-path difference in porting.md is either reproduced or written
    down as an intended change. A rewrite that "looks equivalent" is not shipped.

## Porting workflow (summary — details in porting.md)

1. **Decide the seam:** hot path behind FFI (smallest risk, the host keeps its I/O, auth, config),
   a whole component behind its existing protocol (CLI flags, HTTP API, queue messages), or a strangler
   in front of it. Port the measured hot path first, not the whole codebase.
2. **Baseline:** time and peak memory of the old code on a realistic corpus. Record them in the PR.
3. **Pin behaviour:** golden outputs from the old code for the corpus plus edge cases (empty, huge,
   non-ASCII, negative, NaN, duplicates, invalid input and its exact error).
4. **Port faithfully, idiomatically:** same semantics, Rust shapes (rules 2–4). Translate the source
   language's implicit semantics deliberately: overflow, division/modulo, rounding, float formatting,
   string length/case/ordering, sort stability, map iteration order, null/exception paths.
5. **Differential-test** old vs new until zero diffs (or each diff is an approved behaviour change).
6. **Optimize** with profiles, keeping the differential test green. Re-measure against the baseline.
7. **Ship behind the seam** with the old path still selectable until production confirms parity.

## Quick reference

| Thing | Value |
|---|---|
| Toolchain | `rust-toolchain.toml`: `channel = "1.100"` (apps; bump on purpose) · libraries: `rust-version` (MSRV) in `Cargo.toml`, tested in CI |
| New crate | `cargo new --lib name` (edition 2024) · commit `Cargo.lock` for apps *and* libraries |
| Check loop | `cargo fmt --check && cargo clippy --all-targets --all-features -- -D warnings && cargo nextest run` (+ `cargo test --doc`) |
| Benchmarks | criterion 0.8 (`[[bench]] harness = false`) · gungraun (instruction counts, stable in CI) · `hyperfine` for whole binaries |
| Profiling | `cargo build --profile profiling` → `samply record ./target/profiling/app` or `perf record -g` · `cargo flamegraph` |
| Memory | counting `#[global_allocator]` (peak), `dhat` (allocation sites), `heaptrack`, `size_of::<T>()` + `const _: () = assert!(size_of::<T>() == 16);` |
| Inspect codegen | `cargo asm --rust crate::path::fn` (cargo-show-asm) · `cargo llvm-lines` for generic bloat |
| UB check | `cargo +nightly miri test` · `-Zsanitizer=address` on nightly for FFI-heavy code |
| Fuzzing | `cargo fuzz init && cargo fuzz run target` (nightly, libFuzzer) |
| Supply chain | `cargo deny check` (licenses, advisories, bans, sources) · `cargo audit` · `[lints.cargo] unused_dependencies = "warn"` · cooldown `registry.global-min-publish-age = "7 days"` in `.cargo/config.toml` |
| Type sizes | `String`/`Vec<T>` 24 B · `Box<str>`/`&str`/`Arc<str>`/`Box<[T]>` 16 B · `Option<Box<T>>` 8 B (niche) · `Option<u64>` 16 B vs `Option<NonZeroU64>` 8 B · Rust reorders fields (`{u8,u64,u8}` 16 B; `#[repr(C)]` 24 B) *(verified)* |

## Common mistakes

| Mistake | Consequence | Fix |
|---|---|---|
| `.clone()` to satisfy the borrow checker | Hidden allocations, 10–20× slower collections | Borrow; split borrows; indices; `mem::take` |
| `Rc<RefCell<Node>>` graphs from a GC language | Runtime borrow panics, leaks via cycles, slow | Arena `Vec<Node>` + `u32` ids |
| Default `HashMap` for internal integer keys | 2.4× slower lookups *(measured)* | `FxHashMap` / foldhash, pre-sized |
| `println!`/`write!` to unbuffered stdout or `File` in a loop | Syscall per line, 8.8× slower *(measured)* | `BufWriter` + `lock()`, explicit `flush()` |
| `fn f(s: String)` / `fn f(v: &Vec<T>)` / `fn f(s: &String)` | Forced clones, less general API | `&str`, `&[T]`, `impl AsRef<…>` |
| `format!` in a loop, `to_string()` for comparisons | Allocation per iteration | `write!` into a reused buffer; compare `&str` |
| `unwrap()` on input-derived values | Panics in production (abort over FFI) | `?` with typed errors; `expect` with a reason for invariants |
| `a + b` on untrusted sizes / `x as u32` | Silent wrap/truncation in release *(verified)* | `checked_add`, `try_from` |
| `f64::round` replacing C#/Python `round` | 2.5 → 3 instead of 2 *(verified)* | `round_ties_even` |
| `std::thread::sleep`, `std::fs`, CPU loops in async | Starves the tokio runtime | `tokio::time::sleep`, `tokio::fs`/`spawn_blocking`, rayon |
| `MutexGuard` held across `.await` | Future not `Send`; deadlocks | Scope the guard; restructure; `tokio::sync::Mutex` only if it must span |
| `Arc<Mutex<Vec<T>>>` for parallel results | Lock contention serializes the work | rayon `map().collect()`, per-thread accumulate then merge |
| `-C target-cpu=native` in a release pipeline | SIGILL on older CPUs | Explicit level for a known fleet, or runtime detection |
| `panic = "abort"` in a cdylib that uses `catch_unwind` | Every panic kills the host *(verified)* | Keep `unwind` for libraries behind FFI |
| `#[allow(clippy::…)]` without reason | Stale suppressions hide new issues | `#[expect(lint, reason = "…")]` |
| `lazy_static!` / `once_cell` in new code | Extra dependency | `std::sync::LazyLock` / `OnceLock` |
| Regex built inside the function | Recompiled per call | `static RE: LazyLock<Regex>` |
| `get_unchecked` "for speed" without a profile | UB risk for ~0 gain | Re-slice or `assert!` to hoist the check |
| Benchmarking debug builds or without `black_box` | Meaningless or optimized-away numbers | `--release`, criterion, `std::hint::black_box` |
| Porting without a differential test | Silent behaviour changes (rounding, ordering, case mapping) | Golden files + old-vs-new on generated inputs |

## Stack fit (deliberate choices)

- **Services** (when a Rust service sits next to the .NET ones): axum 0.8 on tokio, `tracing` +
  `tracing-opentelemetry` (same OTLP collector and Grafana dashboards as `noobit:grafana`),
  configuration from environment, `/health` + readiness, graceful shutdown on SIGTERM. sqlx for
  databases (compile-time checked queries, migrations in CI). The SQL rules in `noobit:mssql` /
  `noobit:postgres` / `noobit:sqlite` still apply, including the data-equivalence check for rewrites.
- **Behind a .NET host:** a `cdylib` with a C ABI and `LibraryImport` (source-generated, AOT-safe), not
  a separate HTTP microservice, when the goal is a faster hot path. interop.md has the verified sample.
  A separate process (gRPC/HTTP, or RabbitMQ via `noobit:rabbitmq-messaging`) when isolation, independent
  deployment or a crash boundary matters more than the call overhead.
- **Containers:** multi-stage with `cargo-chef` for dependency caching, `--locked`, a non-root runtime
  user, `gcr.io/distroless/cc` (glibc) or `scratch`/static musl + mimalloc. `noobit:docker` rules apply.
- **CI:** Azure DevOps YAML like the rest (`noobit:ci-pipelines`), with the check loop above, a
  `Cache@2` task over `~/.cargo/registry`, `~/.cargo/git` and `target/` keyed on `Cargo.lock` + toolchain,
  and Miri for crates with `unsafe`. Pipeline sketch: project-setup.md.
- **Tests** live next to the code (`#[cfg(test)] mod tests`) for units and in `tests/` for the public
  API. proptest for invariants, insta for snapshots, nextest as runner. xUnit/Vitest rules don't apply.

## Review checklist

What the `stack-reviewer` agent flags in a diff touching Rust; the reasons are in the sections above:

`.clone()`/`to_string()`/`to_owned()` that only satisfies the borrow checker or feeds a borrowing call. Parameters typed `String`, `Vec<T>`, `&String`, `&Vec<T>`, `&Box<T>` where `&str`/`&[T]`/`&T` works. `Rc<RefCell<…>>` or `Arc<Mutex<…>>` object graphs where an arena/indices or message passing fits. `unwrap()`/`expect()`/indexing/`as` casts on input-derived data in non-test code; library code that panics on bad input; `anyhow`/`Box<dyn Error>` in a library's public API. Unchecked arithmetic on sizes/offsets/money from outside. Default `HashMap` on hot internal keys, or Fx/foldhash on attacker-controlled keys. `HashMap` iteration order leaking into output. Unbuffered `File`/stdout writes in loops, `println!` in hot paths, missing `flush()` on `BufWriter`. `format!`/`collect()`/`Vec::new()` inside hot loops where a reused buffer works. Blocking calls in `async fn`, a `std::sync` guard held across `.await`, unbounded channels or `tokio::spawn` without a bound on concurrency, spawned tasks whose `JoinHandle`/errors are dropped. `unsafe` without a `// SAFETY:` comment per block, a safe function that can cause UB for some input, `unsafe impl Send/Sync` without proof, `static mut`, `transmute` where `from_ne_bytes`/`bytemuck`/`zerocopy` exist, `get_unchecked` without a profile. FFI exports without `catch_unwind` or input validation, `panic = "abort"` in a cdylib, ownership of returned memory not documented (who frees). `lazy_static`/`once_cell`, regexes compiled per call, `#[allow]` without reason, `-C target-cpu=native` in release configs, missing `Cargo.lock`, `*` or git-branch dependencies. A port or "optimization" without before/after numbers or without a differential test against the old behaviour.

## Official docs — verify, don't guess

- The Rust Reference (language semantics, UB list): https://doc.rust-lang.org/reference/ · std docs: https://doc.rust-lang.org/std/
- Edition guide (2024 changes): https://doc.rust-lang.org/edition-guide/rust-2024/
- Release notes (what is stable in which version): https://github.com/rust-lang/rust/blob/master/RELEASES.md · https://releases.rs/
- The Rustonomicon (unsafe, FFI, variance, drop check): https://doc.rust-lang.org/nomicon/
- The Rust Performance Book: https://nnethercote.github.io/perf-book/
- API Guidelines: https://rust-lang.github.io/api-guidelines/
- Cargo book (profiles, lints, workspaces): https://doc.rust-lang.org/cargo/
- Clippy lint list: https://rust-lang.github.io/rust-clippy/master/
- Async book / tokio tutorial: https://rust-lang.github.io/async-book/ · https://tokio.rs/tokio/tutorial
- Unsafe Code Guidelines: https://rust-lang.github.io/unsafe-code-guidelines/ · Miri: https://github.com/rust-lang/miri
- Crate versions and docs: https://crates.io/ · https://docs.rs/
- .NET native interop: https://learn.microsoft.com/dotnet/standard/native-interop/ · PyO3 guide: https://pyo3.rs/ · napi-rs: https://napi.rs/
- **Deep dives for each area are in references/ (table above) — read the matching one before non-trivial work.**
