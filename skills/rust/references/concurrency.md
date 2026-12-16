# Concurrency: threads, rayon, async

Rust prevents data races at compile time (`Send`/`Sync`), not deadlocks, livelocks, starvation or logic
races. The choices below decide whether concurrent Rust is fast and correct.

## Contents

1. Choosing the model
2. `Send` and `Sync`
3. Threads and scoped threads
4. rayon
5. Shared state: locks, atomics, lock-free reads
6. Channels
7. async/tokio essentials
8. Blocking inside async
9. Cancellation, timeouts, shutdown
10. Bounded concurrency and backpressure
11. Testing concurrent code

## 1. Choosing the model

| Workload | Use |
|---|---|
| CPU-bound over a collection | rayon (`par_iter`, `par_chunks`, `join`) |
| A few long-lived workers | `std::thread` + channels |
| Borrowing stack data in worker threads | `std::thread::scope` |
| Thousands of concurrent sockets/requests, mostly waiting | tokio |
| CPU work inside an async service | `spawn_blocking` (short) or a rayon pool + `oneshot` (heavy) |
| A pipeline of stages | channels between threads (bounded), or async streams |

Async does not make code faster; it makes **waiting** cheap. A CLI that reads one file and computes is
faster and simpler without tokio.

## 2. `Send` and `Sync`

- `T: Send`: ownership can move to another thread. `T: Sync`: `&T` can be shared between threads
  (`T: Sync` ⇔ `&T: Send`).
- Not `Send`: `Rc`, raw pointers, `MutexGuard` (must unlock on the locking thread), most FFI handles
  until proven otherwise. Not `Sync`: `Cell`, `RefCell`, `Rc`.
- An `async fn`'s future holds every local that lives across an `.await`. One non-`Send` local alive at an
  await makes the whole future non-`Send`, and `tokio::spawn` rejects it: "future cannot be sent
  between threads safely … `MutexGuard` … used across an await" *(verified with tokio 1.54)*. Fix by
  dropping the value before the await (inner block scope), not by `unsafe impl Send`.
- `unsafe impl Send/Sync for MyType` is a safety proof obligation (safety.md): only for types wrapping
  raw pointers whose target really is thread-safe, with a `// SAFETY:` comment.

## 3. Threads and scoped threads

- `std::thread::scope` lets threads borrow from the enclosing stack; all are joined at scope end. No
  `Arc` cloning for read-only shared input:

  ```rust
  let (left, right) = data.split_at(data.len() / 2);
  let (a, b) = std::thread::scope(|s| {
      let h = s.spawn(|| checksum(left));
      (checksum(right), h.join().expect("worker panicked"))
  });
  ```

- `thread::spawn` needs `'static` data (owned or `Arc`). Always keep the `JoinHandle` and `join()` it:
  a panic in the thread surfaces as `Err` there; dropped handles detach and lose the panic.
- Thread stack: 2 MiB default for spawned threads (`RUST_MIN_STACK` or `Builder::stack_size`). Deep
  recursion ported from a language with larger stacks: convert to an explicit stack (`Vec`), or set the
  size explicitly.
- `std::thread::available_parallelism()` for pool sizing (respects cgroup CPU quotas on Linux).

## 4. rayon

- `use rayon::prelude::*;` then `.par_iter()`, `.par_iter_mut()`, `.into_par_iter()`,
  `.par_chunks(n)`, `.par_sort_unstable()`, `.par_extend()`. Results come back in order for indexed
  iterators (`collect::<Vec<_>>()` preserves order).
- Reduce without locks: `.fold(|| Acc::default(), |acc, x| …).reduce(|| Acc::default(), Acc::merge)`.
  `Arc<Mutex<Vec<_>>>` + `push` from parallel closures serializes the work on the lock.
- Granularity: each item should be meaningful work. For tiny items use `par_chunks`/`with_min_len`.
- rayon has one global pool sized to the cores. Don't block inside it (no I/O, no channel waits that
  depend on other rayon tasks: deadlock risk); build a separate `ThreadPoolBuilder` pool if a library
  must not compete with the application's pool.
- Determinism: floating-point reductions and `find_any` depend on the split. Use `find_first`, integer
  or compensated summation, or a deterministic chunked reduction when output must match a sequential
  version (porting differential tests will catch this).
- Calling rayon from async code: send the work to rayon and await a `tokio::sync::oneshot` receiver;
  never `par_iter` directly on a tokio worker for long work.

## 5. Shared state

- `std::sync::Mutex`/`RwLock` are futex-based, small and fast since 1.62; `parking_lot` is no longer the
  default choice (its remaining benefits: no poisoning, `const` construction, fairness options).
- **Poisoning**: a thread panicking while holding a std lock poisons it; `lock()` then returns `Err`.
  `lock().unwrap()` propagates the panic, which is usually correct (state may be inconsistent).
  `lock().unwrap_or_else(PoisonError::into_inner)` only when the data is valid after any partial update.
- Keep critical sections short: compute outside, lock, swap/insert, unlock. Never call user callbacks,
  do I/O, or `.await` while holding a lock.
- Lock ordering: when several locks are needed, always acquire them in one global order; document it.
- `RwLock` only for read-heavy access with non-trivial read sections; for short reads a `Mutex` is often
  faster. Read-mostly configuration/routing tables: `arc_swap::ArcSwap` (lock-free `load()`, atomic
  replacement) or an `Arc<T>` swapped behind a `Mutex<Arc<T>>` (clone the `Arc` under the lock, read
  outside it).
- Sharded state (`dashmap`, or `[Mutex<HashMap>; N]` by key hash) when one lock is contended.
- Atomics: `Relaxed` for independent counters/statistics; `Release` on the store that publishes data +
  `Acquire` on the load that observes it; `SeqCst` only when reasoning needs a single total order (and
  then document why). `AtomicU64::fetch_add` on one hot counter from many threads is itself a contention
  point: per-thread counters merged on read.
- `OnceLock`/`LazyLock` for one-time initialization; `thread_local!` for per-thread caches (e.g. a
  reusable buffer).
- Condition variables: `Condvar` with a predicate loop (`wait_while`); spurious wakeups happen.

## 6. Channels

- `std::sync::mpsc` (bounded via `sync_channel(n)`) is fine for many uses; `crossbeam-channel` for
  MPMC, `select!`, and better performance under contention. `flume` works in sync and async code.
- **Bound every channel** that crosses a rate boundary (producer faster than consumer): an unbounded
  channel is an unbounded memory leak under load. Pick the capacity from latency/memory budget.
- Shutdown by dropping all senders (receivers see disconnection) rather than sentinel messages.
- tokio: `mpsc::channel(n)` (bounded, `send().await` applies backpressure), `oneshot` for one reply,
  `broadcast` for fan-out (slow receivers get `Lagged`), `watch` for latest-value state.

## 7. async/tokio essentials

- One runtime per process, created in `main` (`#[tokio::main]`, multi-thread by default). Libraries
  never create runtimes or call `block_on` inside async code (panics: "Cannot start a runtime from
  within a runtime").
- `tokio::spawn` needs `Send + 'static` futures and returns a `JoinHandle`. **Keep handles** (or a
  `JoinSet`) and inspect results: a panicking task only surfaces in its `JoinHandle`; errors returned by
  a detached task vanish.
- Structured concurrency: `JoinSet` for dynamic task groups, `tokio::join!`/`try_join!` for a fixed
  set (concurrent on one task, no `'static` needed), `futures::stream::iter(..).buffer_unordered(n)` for
  bounded concurrent processing of a collection.
- Async fns in traits work (`async fn` in trait, stable since 1.75); for `dyn` use or `Send` bounds on
  the returned future, see language.md §5 (`trait_variant::make` adds `Send` variants).
- Async closures (`async |x| …`, 1.85) can borrow from their captures, unlike closures returning
  `async move` blocks.
- `select!` cancels the losing branches by dropping their futures: every branch must be
  **cancellation-safe** (no partially consumed state lost on drop). `tokio::io::AsyncReadExt::read` is;
  `read_exact` and many custom futures are not. Loop-and-select over a long-lived future: pin it outside
  the loop (`tokio::pin!(fut)`) and `select!` on `&mut fut`.
- Locks in async code: `std::sync::Mutex` is fine (and faster) when the guard never crosses an `.await`
  (tokio's docs say so); `tokio::sync::Mutex` only when it must. Restructure to not need it: an actor task
  that owns the state and receives commands over an `mpsc` channel.

## 8. Blocking inside async

A tokio worker that blocks stalls every task scheduled on it. "Blocking" = anything that doesn't yield
within ~10–100 µs:

| Blocking call | Replace with |
|---|---|
| `std::thread::sleep` | `tokio::time::sleep(..).await` |
| `std::fs::*`, blocking file I/O | `tokio::fs` (runs on the blocking pool) or batch it in `spawn_blocking` |
| CPU-heavy computation (parsing big payloads, compression, hashing passwords) | `spawn_blocking` (bounded with a semaphore) or rayon + `oneshot` |
| Synchronous DB/HTTP clients | Their async versions (sqlx, reqwest), or `spawn_blocking` |
| `std::sync::mpsc::Receiver::recv` | `tokio::sync::mpsc` |
| `reqwest::blocking`, `Runtime::block_on` | Async API |

- `spawn_blocking` uses a large pool (512 threads by default): unbounded use under load creates hundreds
  of threads. Bound it with a `Semaphore`.
- Detect stalls with `tokio-console`, or the `RUST_LOG` warnings from your own timing around hot
  `.await` points; in tests, `#[tokio::test(flavor = "current_thread")]` exposes blocking quickly
  (everything stops).

## 9. Cancellation, timeouts, shutdown

- Every network call gets a timeout: `tokio::time::timeout(d, fut).await` or the client's own timeout
  settings. No unbounded waits on external systems.
- Cooperative cancellation: `tokio_util::sync::CancellationToken` passed down (child tokens per
  request/job), checked in `select!` with the work.
- Graceful shutdown for services: listen for SIGTERM/Ctrl-C (`tokio::signal`), stop accepting
  (`axum::serve(..).with_graceful_shutdown(signal)`), cancel the token, await the `JoinSet` with a
  deadline, flush telemetry, exit.
- Drop is synchronous: async cleanup needs an explicit `shutdown().await` method.

## 10. Bounded concurrency and backpressure

- `tokio::sync::Semaphore` (`acquire_owned` before spawning) to cap in-flight work.
- `buffer_unordered(n)` on streams; bounded `mpsc` between stages.
- Connection pools (sqlx, hyper) already bound concurrency; size them, don't wrap them in a second
  unbounded layer.
- For CPU work, the rayon pool size is the bound; don't spawn N threads per request.

## 11. Testing concurrent code

- `#[tokio::test]` (current-thread) for most async tests; `flavor = "multi_thread"` when testing
  `Send`/parallel behaviour. `tokio::time::pause()` + `advance()` for timer logic without real sleeps.
- `loom` exhaustively explores interleavings of small lock-free/atomic components (model-checking);
  use it for hand-written synchronization primitives.
- Miri detects data races in unsafe code (`cargo +nightly miri test`).
- Stress tests: run the concurrent test many times (a shell loop over `cargo nextest run -E 'test(name)'`)
  and under `--release`; races often hide in debug builds.
- ThreadSanitizer on nightly (`-Zsanitizer=thread`) for FFI-heavy concurrent code.
