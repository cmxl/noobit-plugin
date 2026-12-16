# Rust language: decisions and quirks

The rules here decide whether Rust code is idiomatic, fast and maintainable. They are ordered from
everyday decisions to rarer quirks. Version: rustc 1.100, edition 2024.

## Contents

1. Ownership and API design
2. Borrow-checker patterns (what to do instead of cloning)
3. Lifetimes
4. Smart pointers and interior mutability: which one
5. Traits, generics and `dyn`
6. Error handling
7. Iterators and closures
8. Pattern matching and enums
9. Strings, bytes, paths
10. Drop order, RAII and moves
11. Modules, visibility, features
12. Macros
13. Edition 2024 quirks
14. Recent stable features worth using

## 1. Ownership and API design

**Parameters: borrow the most general form.**

| Need | Take | Not |
|---|---|---|
| Read text | `&str` | `String`, `&String` |
| Read a sequence | `&[T]` | `Vec<T>`, `&Vec<T>` |
| Read a path | `impl AsRef<Path>` (public API) or `&Path` | `&str`, `String`, `PathBuf` |
| Iterate input | `impl IntoIterator<Item = T>` | `Vec<T>` |
| Store the value | `String` / `Vec<T>` / `impl Into<String>` | `&str` + clone inside |
| Maybe modify | `Cow<'_, str>` return | always allocate |
| Write output | `&mut impl Write` / `&mut String` / `&mut Vec<T>` (caller reuses) | return a fresh `Vec` per call in a hot loop |

- Return owned values (`String`, `Vec<T>`, `impl Iterator<Item = …> + '_`). Returning references ties the
  result to an argument's lifetime; that is fine for accessors (`fn name(&self) -> &str`), not for
  computed values.
- `impl Into<String>` for constructors that store a string lets callers pass `&str` or a `String` they
  no longer need (no clone).
- `&mut self` methods that produce output should accept a buffer (`fn encode_into(&self, out: &mut
  Vec<u8>)`), with a convenience `fn encode(&self) -> Vec<u8>` on top. Hot loops call the former.
- Builders for structs with many optional fields; `#[non_exhaustive]` on public structs/enums that may
  grow; `#[must_use]` on functions whose result is the whole point (builders, `Result`-like types).
- Implement the standard traits callers expect: `Debug` always (`missing_debug_implementations`),
  `Clone`/`Copy`/`PartialEq`/`Eq`/`Hash`/`Default` where meaningful, `Display` for user-facing values,
  `From` for lossless conversions, `TryFrom` for fallible ones, `FromStr` for parsing, `AsRef`/`Borrow`
  for cheap views. `Borrow` requires `Hash`/`Eq` to agree with the borrowed form: that is what lets a
  `HashMap<String, V>` be queried with `&str`.
- Newtypes (`struct UserId(u64);`) for ids, units and validated values: zero cost, prevent mix-ups,
  and a place for invariants (`struct Email(String)` constructed only via `TryFrom<&str>`).
- Make invalid states unrepresentable: an `enum` instead of a struct with `Option` fields that are
  "only set when status == X".

## 2. Borrow-checker patterns

The borrow checker rejects aliasing + mutation. Restructure instead of cloning:

- **Split borrows:** borrow disjoint fields directly (`let (a, b) = (&mut s.left, &mut s.right);`) instead
  of calling two `&mut self` methods. Methods borrow all of `self`; field access borrows only the field.
  Extract free functions that take the fields they need.
- **Two elements of one slice mutably:** `slice.split_at_mut(mid)`, `slice.get_disjoint_mut([i, j])`
  (stable, returns `Result`), or swap via `slice.swap(i, j)`.
- **Mutate while iterating:** collect the indices/keys first, then mutate; or `retain`/`retain_mut`,
  `extract_if`, `drain(..)`; for maps, `entry()`.
- **Move out of a `&mut`:** `std::mem::take(&mut x)` (leaves `Default`), `mem::replace(&mut x, new)`,
  `Option::take()`. Typical for state machines: `match std::mem::take(&mut self.state) { … }`.
- **Look up, then insert:** `map.entry(k).or_insert_with(|| …)` instead of `if !contains { insert }` and
  instead of `get` then `insert` (double hashing and borrow conflicts).
- **Conditional return of a borrow from a loop** (NLL problem case #3, still rejected): look up the
  index/key first, return by index afterwards, or use `entry()`.
- **Self-referential structs** (a struct holding data and a reference into it) are not expressible in
  safe Rust. Store indices/ranges into the owned buffer instead (`Range<u32>` into a `String`), or
  restructure ownership. Don't reach for `Pin` or `ouroboros` first.
- **Callbacks that need `&mut` state:** pass the state as an argument to the callback
  (`FnMut(&mut State, Event)`) instead of capturing it.
- **Graphs:** arena + indices (`Vec<Node>`, `struct NodeId(u32)`), or `petgraph`. Parent pointers become
  `Option<NodeId>`.

## 3. Lifetimes

- Elision covers most signatures: one input reference → output gets its lifetime; `&self` methods →
  output gets `self`'s lifetime. Write lifetimes only when the compiler asks or when the output borrows
  from a non-`self` argument.
- **Structs holding references** (`struct Parser<'a> { input: &'a str }`) are right for short-lived
  views (parsers, iterators, zero-copy deserialization with `#[serde(borrow)]`). Long-lived structs
  should own their data, or the lifetime infects every user.
- `'static` bound (`T: 'static`) means "contains no non-static borrows", not "lives forever": `String`
  is `'static`. `tokio::spawn` and `std::thread::spawn` require it; `std::thread::scope` doesn't
  (borrow from the stack in scoped threads instead of `Arc`-ing everything).
- `&'static str` for compile-time strings; `Box::leak` only for true process-lifetime data loaded at
  startup (config, interned tables), never per request.
- Variance quirks (rare, but they explain "lifetime may not live long enough" around `&mut`): `&'a mut T`
  is invariant in `T`, so a `&mut Vec<&'static str>` can't accept a shorter-lived `&str`. Cell types and
  `fn(T)` arguments are invariant/contravariant too. Nomicon "Subtyping and Variance".
- Edition 2024: return-position `impl Trait` **captures all in-scope lifetimes by default**. Use
  `impl Trait + use<'a, T>` to capture fewer when a caller needs the result to outlive a borrow.

## 4. Smart pointers and interior mutability

| Need | Use | Notes |
|---|---|---|
| Heap allocation, single owner | `Box<T>` | Recursive types, large values moved often, trait objects |
| Frozen string/slice | `Box<str>`, `Box<[T]>` | 16 B, no capacity slack (`into_boxed_str`) |
| Shared ownership, one thread | `Rc<T>` | Prefer redesigning ownership first |
| Shared ownership, threads | `Arc<T>` | Atomic refcount: clone/drop cost ~ uncontended atomic |
| Shared immutable string | `Arc<str>` | Not `Arc<String>` (double indirection, `clippy::rc_buffer`) |
| Mutate through `&` (Copy data) | `Cell<T>` | No borrow tracking, no runtime cost |
| Mutate through `&`, one thread | `RefCell<T>` | Runtime borrow flag; panics on conflict |
| Mutate shared across threads | `Mutex<T>` / `RwLock<T>` | std versions are futex-based; `RwLock` only for read-heavy, long reads |
| Shared counters/flags | `AtomicU64`, `AtomicBool` | `Relaxed` for statistics, `Acquire`/`Release` for publication |
| Read-mostly config swapped at runtime | `arc_swap::ArcSwap<T>` | Lock-free reads |
| Initialize once | `OnceLock<T>`, `LazyLock<T>` (std) | No `lazy_static`, `once_cell` |
| Break `Rc`/`Arc` cycles | `Weak<T>` | Or avoid cycles with an arena |

- `Rc<RefCell<T>>` everywhere is the signature of a transliterated GC design. It compiles, is slower than
  the original (refcount traffic + borrow flags + pointer chasing), and panics at runtime where the
  original had a data race nobody noticed.
- `Arc::clone(&x)` (not `x.clone()`) in code where a reader could mistake it for a deep copy.
- `Arc<Mutex<T>>` is fine for coarse shared state (a cache, a connection registry). For work
  distribution, prefer channels or rayon.
- `Arc::make_mut` gives clone-on-write; `Arc::unwrap_or_clone` takes the value out when uniquely owned.

## 5. Traits, generics and `dyn`

- **Generics (`impl Trait` / `T: Trait`)**: static dispatch, inlining, monomorphized copies (code size,
  compile time). Default for hot paths and small APIs.
- **`dyn Trait`**: one copy of the code, a vtable call (~1–2 ns, blocks inlining). Right for
  heterogeneous collections (`Vec<Box<dyn Handler>>`), plugin points, and to cut compile time/binary
  size for big generic APIs. An `enum` over the known variants usually beats both for closed sets: static
  dispatch, no allocation, exhaustive `match` (`enum_dispatch` automates it).
- Reduce monomorphization bloat: a thin generic wrapper that converts and calls a non-generic inner
  function (`fn open<P: AsRef<Path>>(p: P) { fn inner(p: &Path) { … } inner(p.as_ref()) }`). Find
  offenders with `cargo llvm-lines`.
- Dyn compatibility (formerly "object safety"): no generic methods, no `Self` by value in arguments/returns
  without `where Self: Sized`. Async fns in traits are not dyn-compatible: use generics, `trait_variant`,
  or return `Pin<Box<dyn Future<Output = T> + Send + '_>>` explicitly.
- Associated types when there is one natural choice per implementer (`Iterator::Item`); generic
  parameters when one type can implement the trait several ways (`From<T>`).
- Orphan rule: implement a foreign trait for a foreign type through a newtype.
- Blanket impls (`impl<T: Display> MyTrait for T`) prevent any other impl later: use sparingly in
  libraries.
- Sealed traits (a private supertrait) for public traits users may call but not implement.
- Marker traits: `Send` (can move to another thread), `Sync` (`&T` can be shared). `Rc`, `RefCell`'s
  `&`, raw pointers and `MutexGuard` (not `Send`) explain most "cannot be sent between threads" errors.

## 6. Error handling

- **Library:** one error enum per public boundary with `thiserror`:

  ```rust
  #[derive(Debug, thiserror::Error)]
  #[non_exhaustive]
  pub enum ParseError {
      #[error("line {line}: unexpected token {token:?}")]
      Unexpected { line: u32, token: String },
      #[error("reading input")]
      Io(#[from] std::io::Error),
  }
  ```

  Keep variants meaningful to callers (they `match` on them). Don't expose dependency error types you may
  swap later; wrap them. `#[error(transparent)]` for pure pass-through.
- **Application:** `anyhow::Result<T>` and `.with_context(|| format!("loading {path:?}"))` at each step,
  so the final report reads like a stack of what was being done. `main` returns `anyhow::Result<()>` or
  prints `{err:#}`/`{err:?}` (chain + backtrace when `RUST_BACKTRACE=1`).
- `?` converts via `From`. Don't sprinkle `map_err(|e| e.to_string())`: it throws away the source chain.
- Error `Display` messages: lowercase, no trailing punctuation, no "error:" prefix, don't repeat the
  source's message (the chain prints it).
- `Option` for "absent is normal", `Result` for "absent is a failure the caller should know about".
  `ok_or_else(|| …)` converts.
- Panics are for bugs (violated invariants), not for input. `expect("…")` text says why the invariant
  holds: `expect("regex literal is valid")`.
- `Result<(), Box<dyn Error>>` is 16 B; `std::io::Error` is 8 B *(verified)*. A large `Err` variant makes
  every `Result` large (`clippy::result_large_err`): box the payload.
- `#[must_use]` is already on `Result`; never `let _ = fallible();` without a comment why ignoring is
  correct.

## 7. Iterators and closures

- Iterator chains compile to the same loops as hand-written code; they also carry exact `size_hint`s
  that let `collect()` allocate once. Prefer them for transformations; use `for` loops for side-effect
  heavy logic with early exits (clearer).
- `iter()` borrows, `iter_mut()` borrows mutably, `into_iter()` consumes. In edition 2021+, arrays'
  `into_iter()` yields values; in 2024, `Box<[T]>` does too.
- Useful adapters people re-implement badly: `chunks`/`chunks_exact`/`as_chunks::<N>()`, `windows`,
  `zip`, `enumerate`, `rev`, `step_by`, `flat_map`, `filter_map`, `take_while`, `skip_while`, `scan`,
  `fold`/`try_fold`, `partition`, `unzip`, `max_by_key`, `min_by`, `sum`/`product`, `any`/`all`/`find`/
  `position`, `dedup` (on `Vec`), `sort_by_key` vs `sort_by_cached_key` (expensive keys), `iter::repeat_n`,
  `iter::from_fn`, `iter::successors`.
- `collect::<Result<Vec<_>, _>>()` short-circuits on the first error. `collect::<String>()` from `char`s
  or `&str`s.
- Don't `collect()` to call `.len()`/`.iter()` again: use `count()` or keep the iterator.
- Closures: `Fn` (shared borrow), `FnMut` (mutable borrow), `FnOnce` (consumes). Accept the most general
  one the API can call (`FnMut` for callbacks called repeatedly). `move` closures take captured values
  by value; edition 2021+ captures individual fields (disjoint capture), not whole structs.
- Returning iterators: `-> impl Iterator<Item = T> + '_`. Boxing (`Box<dyn Iterator>`) only when branches
  return different iterator types and an `either::Either` won't do.

## 8. Pattern matching and enums

- Exhaustive `match` is the point: avoid `_ =>` arms on enums you own, so adding a variant forces every
  site to be revisited.
- `let … else` for early return: `let Some(x) = opt else { return Err(…) };`.
- Let chains (2024): `if let Some(x) = a && let Ok(y) = x.parse::<u32>() && y > 0 { … }` *(verified)*.
- `matches!(v, Pat if cond)` for boolean tests. Binding with `@`: `n @ 1..=9`.
- Enum size = largest variant + tag; one huge variant bloats all of them (`clippy::large_enum_variant`):
  box it. Niche optimization: `Option<&T>`, `Option<Box<T>>`, `Option<NonZeroU32>` and enums with
  unused bit patterns cost no tag *(verified: `Option<Box<T>>` 8 B, `Option<NonZeroU64>` 8 B,
  `Option<u64>` 16 B)*.
- `#[repr(u8)]`/`#[repr(i32)]` on C-like enums used across FFI or stored compactly; never transmute an
  arbitrary integer into an enum (UB for out-of-range values): `TryFrom<u8>` with a match.

## 9. Strings, bytes, paths

- `String`/`&str` are **always valid UTF-8**; `len()` is bytes, not characters (`"é".len()` = 2,
  `.chars().count()` = 1) *(verified)*. Indexing `s[i..j]` panics if `i`/`j` is not on a char boundary:
  use `char_indices`, `find`, or `get(i..j)` (returns `Option`).
- Characters: `char` is a Unicode scalar value (4 B). User-perceived characters (grapheme clusters) need
  `unicode-segmentation`.
- Case mapping is Unicode-correct and may change length: `"ß".to_uppercase()` = `"SS"`,
  `"İ".to_lowercase()` = `"i\u{307}"` *(verified)*. `to_ascii_lowercase`/`eq_ignore_ascii_case` for
  protocol tokens (no allocation).
- `str` ordering is byte-wise = Unicode code-point order. Not locale collation (`icu_collator` if needed)
  and not UTF-16 code-unit order (what .NET/Java/JS "ordinal" sorting uses; differs for characters above
  U+FFFF vs U+E000–U+FFFF).
- Bytes that may not be UTF-8 (files, network, process output): `Vec<u8>`/`&[u8]`, `bstr` for
  string-like operations, `memchr` for search. `String::from_utf8_lossy` returns `Cow` (no allocation
  when valid). Don't validate UTF-8 twice.
- `OsString`/`OsStr` for OS strings (not necessarily UTF-8 on Unix, UTF-16-ish on Windows); `Path`/
  `PathBuf` for paths, `.display()` to print. Never `to_str().unwrap()` a path from the user.
- Building strings: `String::with_capacity` + `push_str`/`write!`; `concat`/`join` on slices;
  `format!` only for one-off construction.
- Parsing numbers: `str::parse::<T>()` is locale-independent (always `.` as decimal separator) and
  rejects leading/trailing whitespace and `+`/`_` variations differently per type: test the edge cases
  you port.
- Float `Display` never uses exponent notation (`1e21` prints `1000000000000000000000`), `Debug` does
  (`1e21`); both print the shortest round-tripping representation (`0.1 + 0.2` →
  `0.30000000000000004`) *(verified)*. Other languages differ (porting.md).

## 10. Drop order, RAII and moves

- Locals drop in reverse declaration order; struct fields in declaration order; tuple/array elements
  front to back.
- `let _ = expr;` drops the value **immediately**; `let _guard = lock();` keeps it to end of scope. A lock
  or span guard bound to `_` does nothing.
- Temporaries live until the end of the enclosing statement: `let n = m.lock().unwrap().len();` releases
  the lock at `;`. In `match m.lock().unwrap().get(..) { … }` (edition ≤ 2021 `if let` too) the guard
  lives for the whole match: a classic self-deadlock when the arm locks again. Edition 2024 drops
  `if let` scrutinee temporaries before `else` and tail-expression temporaries before locals, but bind
  the guard explicitly when it matters.
- `Drop` can't be async and can't return errors: provide an explicit `close(self) -> Result<…>`/
  `flush()`/`shutdown().await` and use `Drop` only as a best-effort fallback (that's why `BufWriter`'s
  drop silently ignores write errors).
- Dropping huge structures (millions of nodes) takes measurable time at exit; CLIs may
  `std::mem::forget` the root on the way out or `std::process::exit` after flushing. Never in libraries.
- Moves are `memcpy`s of the value's stack part. Large structs (several KB arrays) moved often: box them.
  `Copy` only for small plain values (≤ ~16–32 B).

## 11. Modules, visibility, features

- `pub(crate)` by default for internals; `pub` only for the real API. `unreachable_pub` lint keeps it
  honest. Re-export the public surface from `lib.rs` (`pub use`) so the module layout can change.
- One crate per deployable/publishable unit; a workspace for multiple crates, with shared
  `[workspace.dependencies]`, `[workspace.lints]` and `[workspace.package]` (edition, rust-version, license).
- Split a crate when compile times hurt (crates are the unit of parallel compilation and incremental
  caching) or when a boundary must be enforced; not for "organization" alone.
- Cargo features must be **additive** (enabling one never removes API or changes behaviour of another);
  features are unified across the dependency graph. `default-features = false` for libraries that only
  need part of a dependency. Test `--no-default-features` and `--all-features` in CI.
- `#[cfg(test)]` modules for unit tests with access to private items; `tests/` for API-level tests;
  doc tests for examples (run by `cargo test --doc`, not by nextest).

## 12. Macros

- Write a function or generic first. `macro_rules!` for syntax-level repetition (trait impls for many
  types, test tables), procedural macros only when the payoff is large (derives).
- Macros hurt compile time, IDE support and error messages. Proc-macro dependencies (`syn`) are a
  noticeable share of clean build time.
- `$crate::` paths inside exported macros; `#[macro_export]` puts them at the crate root.

## 13. Edition 2024 quirks

All of these were checked on 1.100 unless noted:

- `unsafe extern "C" { … }` is required (plain `extern` block: error). Items inside can be marked `safe
  fn` when they really are safe to call.
- `#[unsafe(no_mangle)]`, `#[unsafe(export_name = …)]`, `#[unsafe(link_section = …)]`: plain forms are
  errors.
- `unsafe_op_in_unsafe_fn` is warn-by-default: an `unsafe fn` body is no longer an implicit unsafe
  block. Wrap each unsafe operation in `unsafe { }` with a `// SAFETY:` comment; deny the lint.
- `static mut`: taking `&`/`&mut` to it is an error. Use atomics, `Mutex`, `OnceLock`, or `&raw mut` for
  FFI.
- `std::env::set_var`/`remove_var` are `unsafe` (racy with other threads reading the environment): set
  configuration before spawning threads, or pass it explicitly.
- RPIT lifetime capture rules (section 3), `if let` / tail-expression temporary scopes (section 10).
- `gen` is a reserved keyword (rename identifiers when migrating).
- Never-type fallback changed to `!` (since 1.100 on **all** editions, where `!` is also stable and
  `Infallible` became an alias of it): code relying on `()` inference around `panic!`/`return` may
  need annotations.
- `cargo fix --edition` migrates most of it; review the diff, especially temporary-scope changes.

## 14. Recent stable features worth using

| Feature | Since | Replaces |
|---|---|---|
| `LazyLock`, `OnceLock` | 1.80 / 1.70 | `lazy_static`, `once_cell` |
| `let … else` | 1.65 | `match` with early `return` |
| Let chains | 1.88 (2024) | nested `if let` |
| Async closures `async \|x\| …` | 1.85 | closures returning `async move` blocks |
| Trait upcasting | 1.86 | manual `as_super()` methods |
| `#[expect(lint, reason = "…")]` | 1.81 | `#[allow]` |
| `Vec::extract_if`, `HashMap::extract_if` | 1.87 / 1.88 | `drain_filter` crates, two-pass retain |
| `slice::get_disjoint_mut` | 1.86 | `split_at_mut` gymnastics |
| `slice::as_chunks::<N>()` | 1.88 | `chunks_exact` + `try_into` |
| `&raw const` / `&raw mut` | 1.82 | `addr_of!` / `addr_of_mut!` |
| Inline `const { }` blocks | 1.79 | helper `const` items |
| `iter::repeat_n` | 1.82 | `repeat().take()` |
| `isqrt`, `midpoint`, `div_ceil` | 1.84 / 1.85 / 1.73 | hand-rolled versions with overflow bugs |
| `std::hint::cold_path` | 1.95 | `#[cold]` helper functions |
| `round_ties_even` | 1.77 | manual banker's rounding |
| `if let` guards in `match` arms | 1.95 | nested `match` in the arm |
| `Allocator` API (`Vec::new_in`, `Box::new_in`) | 1.100 | `allocator-api2`, nightly `allocator_api` |
| Never type `!` | 1.100 | `std::convert::Infallible` (now an alias) |

Check https://releases.rs/ for anything newer than this list before assuming a feature is missing.
