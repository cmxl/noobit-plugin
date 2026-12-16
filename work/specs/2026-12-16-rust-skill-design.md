# Design: `rust` skill (fast, lean, safe Rust; porting to Rust)

**Date:** 2026-12-16
**Status:** implemented
**Ships as:** v1.15.0

## Motivation

Rust is used here mostly to make existing code **use less memory, run faster, or be safer**, often by
rewriting a hot path or component from another language. Those gains only appear when the Rust is
idiomatic: a transliterated port (clones, `Rc<RefCell>` graphs, default `HashMap`, `println!` in loops,
`unwrap()` error handling) is often barely faster than the original, and silently changes behaviour
(rounding, ordering, overflow, string semantics). The skill gives Claude deep knowledge of the language
and its quirks first, and a porting workflow that proves parity before optimizing. Porting is a frequent
use, not the only one, so the workflow is language-agnostic (C/C++, C#, Java/Kotlin, Go, Python, JS/TS).

## Research and verification

Everything was checked live in December 2026 on rustc/cargo **1.100.1** (x86-64 Linux, 4 vCPU), against
the 1.100.1 release notes and the Cargo book shipped with that toolchain, crates.io for crate versions,
and the crates' own sources/READMEs where a claim depended on them.

Verified (probe crates in the session scratchpad):
- Edition 2024: `unsafe extern` blocks and `#[unsafe(no_mangle)]` are hard errors otherwise, references
  to `static mut` are errors, `unsafe_op_in_unsafe_fn` warns.
- Release builds wrap `255u8 + 1` to 0, debug panics; `as` truncation/saturation values; division and
  remainder signs; `round` vs `round_ties_even`; UTF-8 lengths and Unicode case mapping; float
  `Display`/`Debug` formatting.
- Type sizes (`String` 24, `Box<str>` 16, niche optimizations, field reordering vs `repr(C)`).
- Features compiled on stable: let chains, trait upcasting, `extract_if`, `get_disjoint_mut`,
  `as_chunks`, async closures, `cold_path`, `NumBuffer`, and the **`Allocator` API stabilized in 1.100**
  (hand-written bump allocator with `Vec::new_in`/`Box::new_in`). `std::simd` is still nightly-only.
- Cargo 1.100: `[lints.cargo] unused_dependencies` (also via `[workspace.lints]`), dependency cooldown
  `registry.global-min-publish-age` ("Locking … as of 7 days ago"), `build.warnings = "deny"`; the full
  recommended `[lints]` table compiles without unknown-lint warnings.
- `catch_unwind` catches nothing under `panic = "abort"`.
- Miri reports a use-after-realloc that plain `cargo test` passes.
- tokio 1.54 rejects a spawned future holding a `std::sync::MutexGuard` across `.await`.
- Interop: Rust cdylib called from **.NET 10** via `LibraryImport` (spans, two-call buffer protocol,
  `SafeHandle`, status codes); an uncaught panic aborts the .NET host (exit 134). PyO3 0.30 + maturin 1.16
  (`py.detach`, declarative `#[pymodule]`, panics surface as `PanicException`, a `BaseException`).
  napi-rs 3: a panic aborts Node by default; `#[napi(catch_unwind)]` turns it into a JS error.
- Porting semantics checked against real .NET 10 and Python 3.13 output: banker's rounding, overflow
  wrap, float→int saturation (.NET 9+), number formatting (`1E+21`/`1e+21`), UTF-16 lengths, simple vs
  full case mapping (`ß`), culture vs ordinal comparison, `Array.Sort` instability vs stable `OrderBy`,
  `Dictionary` insertion-order enumeration, `(decimal)double` 15-significant-digit rounding, `decimal`
  scale in `ToString()`.

Measured (medians of 7 runs, indicative): SipHash vs foldhash/Fx 2.3–2.4× (pre-sizing another 23 %),
`write!` into one buffer vs `format!` per item 2.8×, clone vs borrow of 2 M strings 18×, `println!` vs
locked `BufWriter` 8.8×, mimalloc vs glibc 1.6–3.1× on allocation-heavy loops, `with_capacity` mostly a
peak-memory win for `Vec` (12.6 → 8.0 MB) and `shrink_to_fit` raising the peak, string representations for
1 M short strings (40 / 27 / 24 / 15 MB), .NET → Rust call overhead ~1.6–1.9 ns.

Corrected during verification: foldhash's README disclaims HashDoS resistance against interactive
attackers, so the rule is "std SipHash for attacker-controlled keys", not "a seeded fast hasher".

## Decision

One knowledge skill, `rust`, shaped like `winui`/`grafana`:
- `SKILL.md`: version facts, 15 core rules (measure, ownership at the edges, data over object graphs,
  errors, explicit integers, hasher choice, allocations, buffered I/O, loops, rayon vs tokio, unsafe,
  FFI panics, release profile, lints, port parity), porting workflow summary, quick reference, mistakes
  table, stack fit, review checklist, docs.
- `references/`: `language.md` (ownership/API design, borrow-checker patterns, lifetimes, pointers,
  traits, errors, iterators, strings, drop order, edition 2024, recent features), `performance.md`,
  `concurrency.md`, `safety.md`, `porting.md` (seams, baseline, differential testing, trap tables for six
  source-language families, idiom translation, report template), `interop.md` (C ABI, .NET, Python,
  Node, C/C++, packaging), `project-setup.md` (workspace, toolchain, lints, profiles, deny, Azure
  DevOps, containers, releases).

Integration:
- hooks: `.rs` edits are tracked for the Stop gate and formatted with rustfmt inside Cargo packages
  (edition from `Cargo.toml`, following `edition.workspace = true`; formatted via stdin so declared child
  modules aren't rewritten; unparseable code is left alone); `Cargo.toml` marks a repo as in-stack for
  the Stop gate; session-start nudge names Rust. Seven new Pester cases.
- `stack-reviewer` dimension 10 points at the `rust` review checklist; `test-guardian`, `/noobit:ship`
  and `/noobit:surgical` know the Rust commands/skill; `CLAUDE.md.example` row; README; `plugin.json`
  1.15.0.
- evals: 3 positive and 2 negative trigger cases (a C# `Span` question, and polars used from Python),
  3 behaviour cases (review of a slow word counter, C# → Rust port behind `LibraryImport`, napi-rs addon
  aborting Node); the no-noobit negative covers `rust`.

Cost: always-on ~+150 tokens (CI estimate ~4.46k of the 4.6k budget); `rust` on invoke ~9k tokens.

## Non-goals

Embedded/`no_std`, kernel and WASM front-end frameworks, game engines, a project template (the setup
reference carries the verified configuration instead), GitHub Actions (the stack's CI is Azure DevOps).
