# Performance and memory

Numbers marked *(measured)* come from the probe run in December 2026: rustc 1.100.1, x86-64 Linux,
4 vCPU, glibc malloc unless stated, median of 7 runs, 2 M elements. They show direction and rough size;
re-measure on your hardware and data before quoting them.

## Contents

1. Workflow: measure, profile, change one thing
2. Build configuration (profiles, LTO, target CPU, PGO)
3. Allocations
4. Memory layout and type sizes
5. Hashing and maps
6. Strings and formatting
7. I/O
8. Loops, bounds checks, branches
9. SIMD
10. Parallelism (summary; details in concurrency.md)
11. Serialization
12. Benchmark harness
13. Measured numbers

## 1. Workflow

1. **Define the metric and the corpus**: wall time per request/file, throughput, p99 latency, peak RSS,
   allocations. Use production-like inputs; synthetic data hides cache and branch behaviour.
2. **Baseline in release** (`cargo build --release`, or the `profiling` profile below). Record numbers.
3. **Profile, don't guess.** CPU: `samply record ./target/profiling/app args` (Firefox Profiler UI,
   no root needed) or `perf record -g --call-graph=dwarf` + `perf report`/`cargo flamegraph`.
   Allocations: `dhat` (heap profiler crate, shows allocation sites and counts), `heaptrack`, or a
   counting `#[global_allocator]` for peak bytes (section 4). Instructions/cache misses:
   `perf stat -e cycles,instructions,cache-misses`, or gungraun in CI.
4. **Fix the biggest thing first**, in this order of typical payoff: algorithm and data structure
   (O(n²) → O(n log n), the wrong collection) → allocations and copies → hashing → I/O buffering →
   memory layout/cache behaviour → branch/bounds-check micro-tuning → SIMD/unsafe.
5. **One change at a time**, re-measure, keep the change only if it moves the metric beyond noise.
   criterion reports confidence intervals; trust "no change" when it says so.
6. **Check the generated code** for the innermost loop when it matters: `cargo asm --rust
   crate::module::function` (cargo-show-asm) shows whether it vectorized and where bounds checks remain.

## 2. Build configuration

```toml
[profile.release]
lto = "fat"              # cross-crate inlining; "thin" if link time hurts
codegen-units = 1        # better optimization, slower build
debug = "line-tables-only"   # symbolized profiles/backtraces, small binaries
# panic = "abort"        # binaries only: smaller, slightly faster; never for FFI libraries (safety.md)
# overflow-checks = true # when silent wrapping is worse than ~1-5 % speed

[profile.profiling]      # cargo build --profile profiling
inherits = "release"
debug = true

[profile.dev.package."*"]
opt-level = 2            # optimized dependencies keep debug builds usable (image/crypto/regex-heavy code)
```

- `opt-level = 3` is the release default. `"s"`/`"z"` only for size-constrained targets (WASM): they
  disable some vectorization.
- **Target CPU:** the default `x86-64` baseline has no AVX/AVX2. For binaries running on a known fleet,
  `-C target-cpu=x86-64-v3` (AVX2, BMI2, FMA; Haswell+ / Zen) in `.cargo/config.toml` under
  `[target.x86_64-unknown-linux-gnu] rustflags`. Never `native` in CI-built release artifacts: the
  binary crashes with SIGILL on older CPUs. For broad distribution, keep the baseline and dispatch at
  runtime (section 9).
- **PGO:** `cargo pgo build` → run a representative workload → `cargo pgo optimize`. Pays off on large,
  branchy code (parsers, interpreters, compilers), little on tight numeric loops. Rust 1.100 also
  stabilized `-Cprofile-sample-use` (sample-based PGO from `perf` profiles). BOLT (`cargo pgo bolt`) on
  top for the last few percent of very large binaries.
- **Linker:** `lld` is the default on x86-64 Linux since 1.90, which mainly helps link time. `mold` for
  even faster dev links.
- **Allocator** (section 3) and **`panic = "abort"`** are profile-level decisions too.
- Inlining across crates: generic functions are always inlinable; small non-generic public functions
  in libraries need `#[inline]` unless the consumer uses LTO. Don't sprinkle `#[inline(always)]`; it
  bloats code and can slow things down. Mark error/slow paths `#[cold]` + `#[inline(never)]` or call
  `std::hint::cold_path()` (1.95) in the unlikely branch.

## 3. Allocations

Allocation is the most common hidden cost in ported code. Each `String`, `Vec`, `Box`, `format!`,
`to_string()`, `clone()` of an owned type, and `collect()` allocates.

- **Reuse buffers**: hoist `Vec`/`String` out of the loop and `clear()` it (keeps capacity). Pass
  `&mut Vec<T>` output parameters into hot functions.
- **Pre-size**: `Vec::with_capacity(n)`, `String::with_capacity(n)`, `HashMap::with_capacity_and_hasher`.
  For `Vec<u64>`, growth by doubling was cheap in time (2.04 vs 1.84 ms) *(measured)* but raised **peak**
  memory to 12.6 MB vs 8.0 MB for 1 M elements, because the old buffer and the new one coexist during
  reallocation *(measured)*. For hash maps, pre-sizing saved 23 % time (rehashing) *(measured)*.
  `collect()` from an iterator with an exact `size_hint` (ranges, `map` over slices) allocates once.
- **`shrink_to_fit` costs a reallocation**: it raised the peak to 16.4 MB in the measurement above
  *(measured)*. Use it (or `into_boxed_slice()`) only on long-lived data after building, when the slack
  matters.
- **Avoid per-item heap objects**: `Vec<String>` of short strings = one allocation per item + 24 B header.
  Alternatives: `Box<str>` (16 B header, exact size), `CompactString`/`SmolStr` (inline up to 24 B /
  23 B), one concatenated `String` + `Vec<u32>` offsets (string table), interning (`lasso`, or a
  `HashMap<Box<str>, u32>` + `Vec<Box<str>>`).
- **Small collections**: `SmallVec<[T; N]>` (inline up to N, then heap), `ArrayVec<T, N>` (fixed max, no
  heap), `TinyVec`. Profile: large `N` makes the struct big and moves expensive.
- **Clone-on-write**: return `Cow<'_, str>` from functions that usually pass input through (escaping,
  normalization).
- **Shared buffers**: `bytes::Bytes` (cheap clone + slicing of one allocation) for network payloads;
  `Arc<[T]>`/`Arc<str>` for immutable shared data.
- **Arenas**: for many objects with one lifetime (a request, a parse, a compiler pass) allocate them in
  a bump arena and free everything at once. Since **1.100 the `Allocator` API is stable**, so
  `Vec::new_in(&arena)` / `Box::new_in(x, &arena)` work on stable *(verified with a hand-written bump
  allocator)*. `bumpalo` (3.20) provides a mature arena; check its docs for which allocator trait it
  implements in your version. A `Vec<Node>` + `u32` indices is the simplest arena of all.
- **Global allocator**: glibc malloc is reasonable, musl's is slow, Windows' is OK. For allocation-heavy
  workloads swap in `mimalloc` (or `tikv-jemallocator` on Linux for long-running services with
  fragmentation issues; it also has heap profiling). Measured with mimalloc 0.1.52: 2 M small
  `String` alloc+drop 25.5 → 15.7 ms (1.6×), cloning 2 M `String`s 104.8 → 33.5 ms (3.1×) *(measured)*.

  ```rust
  #[global_allocator]
  static GLOBAL: mimalloc::MiMalloc = mimalloc::MiMalloc;
  ```

  Only in binaries (never in libraries: the application decides). Re-measure RSS too: allocators trade
  memory for speed differently.

## 4. Memory layout and type sizes

Verified sizes on x86-64 *(verified)*:

| Type | Size |
|---|---|
| `String`, `Vec<T>`, `Option<String>` | 24 B (ptr, cap, len; the niche makes `Option` free) |
| `&str`, `&[T]`, `Box<str>`, `Box<[T]>`, `Arc<str>` | 16 B (ptr, len) |
| `Box<T>`, `&T`, `Option<Box<T>>`, `Option<&T>` | 8 B |
| `Option<u64>` | 16 B; `Option<NonZeroU64>` 8 B |
| `struct { a: u8, b: u64, c: u8 }` | 16 B (Rust reorders fields); with `#[repr(C)]` 24 B |
| `enum { A(u32), B(u16) }` | 8 B |
| `std::io::Error` | 8 B; `Result<(), Box<dyn Error>>` 16 B |

- **Lock in sizes of hot types** with a compile-time assert so regressions fail the build:
  `const _: () = assert!(std::mem::size_of::<Token>() == 16);`
- **Enums**: size = largest variant + discriminant (often absorbed by a niche). Box the rare big variant
  (`clippy::large_enum_variant`).
- **Narrow integers** where the domain allows: `u32` indices instead of `usize` halve index arrays;
  `u16`/`u8` for small enumerations; `NonZeroU32` ids get free `Option`.
- **Struct of arrays** (`xs: Vec<f32>, ys: Vec<f32>`) instead of array of structs when loops touch one
  field across many items: better cache use and auto-vectorization.
- **Avoid pointer chasing**: `Vec<T>` over `LinkedList`, `Vec<Box<T>>`, `BTreeMap` for small sets, and
  `HashMap<K, Box<V>>`. A sorted `Vec` + `binary_search` beats a map for small or read-mostly sets.
- **False sharing** in concurrent counters: pad per-thread data to a cache line
  (`crossbeam_utils::CachePadded`).
- **Large stack values**: arrays of several KB on the stack and moved around cost `memcpy`s and risk
  stack overflow on threads with small stacks (2 MiB default for spawned threads, less in some
  runtimes). Box them (`clippy::large_stack_arrays`, `large_types_passed_by_value`).
- **Measure memory, not only time**: a counting allocator gives exact live and peak bytes requested
  (malloc adds per-allocation overhead on top: roughly 8–16 B with glibc, plus size-class rounding).

  ```rust
  use std::alloc::{GlobalAlloc, Layout, System};
  use std::sync::atomic::{AtomicUsize, Ordering::Relaxed};
  struct Counting;
  static CUR: AtomicUsize = AtomicUsize::new(0);
  static PEAK: AtomicUsize = AtomicUsize::new(0);
  // SAFETY: delegates to System; only adds bookkeeping.
  unsafe impl GlobalAlloc for Counting {
      unsafe fn alloc(&self, l: Layout) -> *mut u8 {
          let now = CUR.fetch_add(l.size(), Relaxed) + l.size();
          PEAK.fetch_max(now, Relaxed);
          // SAFETY: same contract as the caller's.
          unsafe { System.alloc(l) }
      }
      unsafe fn dealloc(&self, p: *mut u8, l: Layout) {
          CUR.fetch_sub(l.size(), Relaxed);
          // SAFETY: `p` was allocated by `System.alloc` with layout `l`.
          unsafe { System.dealloc(p, l) }
      }
  }
  #[global_allocator]
  static A: Counting = Counting;
  ```

  Measured for 1 M 11-byte strings *(measured, requested bytes)*: `Vec<String>` 40 MB ·
  `Vec<Box<str>>` 27 MB · `Vec<CompactString>` 24 MB (all inline, no heap per item) · one `String` +
  `Vec<u32>` offsets 15 MB live (26.5 MB peak while growing). With real malloc overhead the per-item
  versions lose even more.

## 5. Hashing and maps

- `std::collections::HashMap` = hashbrown (SwissTable) + SipHash-1-3 with random keys. The table is
  fast; the hasher is the cost. Measured insert+lookup of 2 M keys *(measured)*:

  | Keys | SipHash (std) | FxHash (rustc-hash 2.1) | foldhash 0.2 | foldhash + pre-sized |
  |---|---|---|---|---|
  | `u64` | 398 ms | 165 ms | 163 ms | 125 ms |
  | short `&str` | 924 ms | – | 401 ms | – |

- **Choose by threat model**: keys from untrusted input (HTTP headers, JSON object keys, user-chosen
  ids) → keep std's `RandomState` (SipHash, random keys). foldhash's README is explicit that it is only
  "minimally DoS-resistant" and **does not claim HashDoS resistance against interactive attackers**.
  Internal keys (interned ids, AST nodes, integer ids, keys you generated) → `foldhash::HashMap` /
  `foldhash::fast::RandomState` (randomly seeded per map, good distribution) or `FxHashMap`/`FxHashSet`
  (rustc-hash; deterministic, weaker distribution for some key patterns such as multiples of large
  powers of two). Neither output is stable across versions: never persist hashes.
- `entry()` API for insert-or-update (one hash). `get_mut` + `insert` is two lookups.
- Query `HashMap<String, V>` with `&str` (via `Borrow`), never with `&key.to_string()`.
- Iteration order of `HashMap`/`HashSet` is **random per process** (std RandomState). If output order is
  observable (JSON, CSV, logs, tests, hashes over content): `IndexMap` (insertion order),
  `BTreeMap` (sorted), or sort before emitting.
- `BTreeMap` for ordered iteration, range queries, or small maps with cheap comparisons. A sorted
  `Vec<(K, V)>` + `binary_search_by_key` for read-only lookup tables.
- Integer keys in a dense range: just a `Vec<Option<V>>` indexed by the key.

## 6. Strings and formatting

- `format!` allocates a new `String` each time. In a loop, `write!(buf, …)` into one reused `String`
  (`use std::fmt::Write`) was 2.8× faster (26.5 → 9.4 ms for 500 k items) *(measured)*.
  `clippy::format_push_string` catches `s.push_str(&format!(…))`.
- `to_string()` on `&str` allocates; compare `&str`s directly. `clippy::inefficient_to_string`,
  `cmp_owned`.
- Integer/float to text in hot paths: `itoa`/`ryu` (no formatting machinery), or
  `n.format_into(&mut std::fmt::NumBuffer::new())` (std since 1.99, no allocation) *(verified)*.
- Byte-oriented processing (ASCII protocols, CSV, logs): work on `&[u8]` with `memchr`/`memchr::memmem`
  and only convert the fields you need. `str::from_utf8` validation is fast (SIMD) but not free; do it
  once.
- Regex: compile once (`static RE: LazyLock<Regex>`), prefer `is_match` over `find` over `captures`
  (each is more expensive), use `RegexSet` for many patterns, `aho-corasick` for many literal
  substrings, `memchr::memmem` for one literal. The `regex` crate guarantees linear time and has **no
  backreferences or look-around**; `fancy-regex` has them (with backtracking costs).
- Case-insensitive ASCII comparison: `eq_ignore_ascii_case` (no allocation) instead of
  `to_lowercase() ==`.

## 7. I/O

- `println!`/`print!` lock stdout and, because stdout is line-buffered, write per line. 1 M lines:
  117 ms with `println!` vs 13 ms via `BufWriter::new(stdout().lock())` (8.8×) *(measured)*:

  ```rust
  use std::io::{self, BufWriter, Write};
  let mut out = BufWriter::new(io::stdout().lock());
  for r in rows { writeln!(out, "{}\t{}", r.id, r.name)?; }
  out.flush()?;   // BufWriter's drop ignores errors
  ```

- Files: `BufReader::new(File::open(p)?)` / `BufWriter::new(File::create(p)?)`; raw `File` reads/writes
  are syscalls. Default buffer 8 KiB; `with_capacity(64 * 1024)` for big sequential I/O.
- Line reading: `reader.lines()` allocates a `String` per line. Reuse one:

  ```rust
  let mut line = String::new();
  while reader.read_line(&mut line)? != 0 {
      process(line.trim_end());
      line.clear();
  }
  ```

  Or `read_until(b'\n', &mut buf)` for bytes, or read the whole file (`fs::read`) when it fits in memory:
  one syscall-heavy step, then slices into it (zero-copy parsing).
- Huge read-only files: `memmap2::Mmap` (unsafe: the file must not be truncated by another process while
  mapped; document that).
- Async I/O (tokio) is for **many concurrent** connections/files, not for speed of one stream; a single
  sequential file read is faster with blocking `std::fs` (tokio's fs runs on a blocking thread pool anyway).
- Many small writes to a socket: `BufWriter` around the stream, or build the frame in a `Vec<u8>` and
  `write_all` once. Set `TCP_NODELAY` for request/response protocols.

## 8. Loops, bounds checks, branches

- Iterators and `for x in &v` avoid bounds checks entirely. An index loop over `0..v.len()` was as fast
  in the measurement (0.70 vs 0.74 ms for a 2 M sum) *(measured)* because LLVM proved the bound; that
  proof fails when indices come from elsewhere (`v[idx[i]]`) or when two slices of unknown relative
  length are indexed with the same `i`.
- Help the optimizer: re-slice to the length used (`let (a, b) = (&a[..n], &b[..n]);`), `assert!(i + 3 <
  v.len())` once before a loop body that reads `v[i..=i+3]`, iterate with `zip`, `chunks_exact`, or
  `as_chunks::<N>()` (fixed-size chunks the compiler can unroll and vectorize).
- `get_unchecked` only after a profile proves the check costs, with a `// SAFETY:` comment and a
  `debug_assert!` of the same condition. Usually re-slicing gets the same code safely.
- Branchy code on unpredictable data: compute both sides and select (`if c { a } else { b }` on plain
  values often becomes `cmov`), or sort/partition input first. Check with `perf stat -e branch-misses`.
- `sort_unstable*` is faster than `sort*` and doesn't allocate; use stable `sort` only when equal
  elements' order matters (it often does when porting: porting.md). `select_nth_unstable` for top-k or
  medians instead of sorting everything. `sort_by_cached_key` when the key is expensive.
- Floating-point reductions don't vectorize by default because reordering changes the result
  (non-associative). Sum in chunks with several accumulators (`[f64; 8]`), or accept the reordering
  explicitly; never assume a parallel/vectorized sum equals the sequential one bit for bit.
- Division by a runtime constant in a hot loop: precompute (`strength_reduce` crate) or use powers of two.

## 9. SIMD

- First check whether the loop auto-vectorizes (`cargo asm`, look for `ymm`/`zmm` registers or
  `vpadd`/`vmul`). Simple slice loops over primitive types with `chunks_exact`/`zip` usually do once the
  target allows it (section 2).
- `std::simd` (portable SIMD) is still **nightly-only** *(verified)*. On stable:
  - `core::arch::x86_64` / `aarch64` intrinsics (AVX-512 target features stable since 1.89) behind
    `#[target_feature(enable = "avx2")]` functions, chosen at runtime with
    `is_x86_feature_detected!("avx2")`. Calling a `#[target_feature]` function is `unsafe` unless the
    caller has the same features: the check is the safety proof.
  - Crates that already did it: `memchr`, `simdutf8`, `aho-corasick`, `sonic-rs`/`simd-json` (JSON),
    `wide`/`pulp` (portable wrappers), `multiversion` (compiles a function for several targets and
    dispatches at runtime).
- Keep a scalar fallback and test both paths (force the fallback in tests).

## 10. Parallelism

- rayon `par_iter()`/`par_chunks()`/`par_sort_unstable()` for CPU-bound data parallelism; it splits work
  adaptively and joins. Use `fold` + `reduce` to keep per-thread accumulators instead of a shared
  `Mutex`.
- Parallelize the outer loop with enough work per item (≥ ~10–100 µs); tiny items drown in scheduling.
- Results must not depend on scheduling: floating-point sums and "first match" (use `find_first`, not
  `find_any`, when the first in order matters) are the usual surprises.
- Details, async, and locks: concurrency.md.

## 11. Serialization

- serde with derived types, not `serde_json::Value` trees (an allocation per node, map per object).
- Zero-copy: `#[serde(borrow)] name: &'a str` / `Cow<'a, str>` from `serde_json::from_slice`/`from_str`
  (fails for strings with escapes when the field is `&str`; `Cow` handles both).
- `serde_json::from_reader` is slower than reading into memory and calling `from_slice` (stated in
  serde_json's docs); `to_writer` into a `BufWriter`.
- Faster JSON when it is the bottleneck: `sonic-rs` (SIMD, serde-compatible). Binary formats between Rust
  services: `bincode`/`postcard`; schema'd and cross-language: protobuf (`prost`) or FlatBuffers/
  Cap'n Proto for zero-copy reads.
- `#[serde(deny_unknown_fields)]` where strictness matters (config); unknown fields cost little
  otherwise.

## 12. Benchmark harness

criterion 0.8 (statistics, regression detection):

```toml
[dev-dependencies]
criterion = "0.8"

[[bench]]
name = "parse"
harness = false
```

```rust
use criterion::{criterion_group, criterion_main, Criterion, Throughput};
use std::hint::black_box;

fn bench(c: &mut Criterion) {
    let input = std::fs::read("benches/data/sample.log").unwrap();
    let mut g = c.benchmark_group("parse");
    g.throughput(Throughput::Bytes(input.len() as u64));
    g.bench_function("v2", |b| b.iter(|| mycrate::parse(black_box(&input))));
    g.finish();
}
criterion_group!(benches, bench);
criterion_main!(benches);
```

- `black_box` inputs and results so the optimizer can't delete or constant-fold the work.
- Benchmark the same inputs as the production workload; include small and large sizes.
- `cargo bench -- --save-baseline before` … `--baseline before` to compare branches.
- CI machines are noisy: use gungraun (instruction counts via Valgrind; renamed from iai-callgrind) for
  regression gates, criterion for local decisions.
- Whole programs: `hyperfine --warmup 3 'old-binary input' 'new-binary input'`; peak memory with
  `/usr/bin/time -v` (Maximum resident set size).

## 13. Measured numbers (probe, December 2026)

| Workload (2 M items unless stated) | Slow form | Fast form | Factor |
|---|---|---|---|
| HashMap `u64` insert+get | SipHash 398 ms | foldhash 163 ms, pre-sized 125 ms | 2.4–3.2× |
| HashMap short `&str` insert+get | SipHash 924 ms | foldhash 401 ms | 2.3× |
| Text building, 500 k items | `push_str(&format!(…))` 26.5 ms | `write!` into one buffer 9.4 ms | 2.8× |
| Copy a `Vec<String>` | clone each 104.8 ms | borrow as `Vec<&str>` 5.8 ms | 18× |
| 1 M lines to stdout | `println!` 117 ms | `BufWriter` + `lock()` 13 ms | 8.8× |
| 2 M `to_string()` alloc+drop | glibc 25.5 ms | mimalloc 15.7 ms | 1.6× |
| Clone 2 M `String`s | glibc 104.8 ms | mimalloc 33.5 ms | 3.1× |
| `Vec<u64>` push 2 M | no capacity 2.04 ms | `with_capacity` 1.84 ms | 1.1× time, 1.6× lower peak memory |
| Sum 2 M `u64` | index loop 0.70 ms | iterator 0.74 ms | equal |
