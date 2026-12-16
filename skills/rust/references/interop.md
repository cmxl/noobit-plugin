# Interop: Rust inside another runtime

Verified in December 2026 on Linux x86-64: rustc 1.100.1 cdylib called from **.NET 10.0.116**
(`LibraryImport`), **Python 3.13** (PyO3 0.30.1 + maturin 1.16), **Node 22** (napi 3.17 / napi-derive
3.8). Rules marked *(verified)* were reproduced there.

## Contents

1. Boundary design rules (all hosts)
2. C ABI exports in edition 2024
3. .NET (`LibraryImport`) — verified sample
4. Python (PyO3 + maturin)
5. Node.js (napi-rs)
6. C and C++
7. Packaging native libraries
8. Testing the boundary

## 1. Boundary design rules (all hosts)

- **Coarse-grained calls.** A trivial .NET → Rust call costs ~1.6–1.9 ns, ~1.3 ns with
  `[SuppressGCTransition]` *(measured, 50 M calls)*: cheap, but marshaling, validation and the host's
  own overhead add up. Pass whole buffers/batches (a column, a file's bytes, a list of records), not one
  item per call. Python and Node calls cost far more per call than .NET.
- **Plain data across the boundary**: integers, floats, pointers + lengths, opaque handles, status codes.
  No Rust types (`String`, `Vec`, `Option`, enums with data, trait objects) and no host objects in the
  C ABI. Higher-level bindings (PyO3, napi-rs) convert for you; still prefer flat inputs.
- **Text is UTF-8 bytes + length.** Not NUL-terminated `CStr` unless the other side is C; .NET strings
  are UTF-16 (encode once on the managed side into a pooled buffer, or accept UTF-16 with `&[u16]` and
  `String::from_utf16`). Validate UTF-8 once at entry (`str::from_utf8`), return a status on failure.
- **Ownership rule per function, written in its docs.** Preferred: the **caller allocates** output
  buffers (two-call protocol: call with a small/empty buffer, get `BufferTooSmall` + the needed size,
  retry) *(verified)*. When Rust must allocate (variable-size results, long-lived objects), return an
  **opaque handle** with a paired `*_free` function and wrap it in the host's finalizable handle type
  (`SafeHandle`, PyO3 class, napi class). Never free Rust memory with the host's allocator or the
  reverse.
- **No panics cross the boundary** (safety.md §5). Each export validates its input and wraps its body
  in `catch_unwind`; the library keeps `panic = "unwind"`. What happens without it depends on the host:
  - C ABI from .NET: process aborts, SIGABRT exit 134, no managed exception *(verified)*;
  - napi-rs: **also aborts Node** (exit 134) unless the function is marked `#[napi(catch_unwind)]`,
    which turns the panic into a JS `Error` *(verified)*;
  - PyO3: panics become `pyo3_runtime.PanicException`, which derives from `BaseException`, **not
    `Exception`**, so `except Exception:` does not catch it *(verified)*. Return `PyResult` errors for
    expected failures.
- **Errors as status codes** (C ABI) with an optional `*_last_error_message(buf, cap)` thread-local
  detail, or as host exceptions through the binding framework.
- **Threading**: document whether the library is thread-safe. Handles used from several host threads need
  `Send + Sync` internals. Release the host lock during long work (PyO3 `py.detach`), and never call back
  into the host from a Rust thread it doesn't know.
- **Callbacks** from Rust into the host: avoid in hot paths (each crossing costs a transition and
  prevents inlining). Prefer returning results in bulk.
- **Version the ABI**: export `*_abi_version()` and check it on load; additive changes only, new functions
  for new behaviour.

## 2. C ABI exports in edition 2024

```rust
use std::panic::{catch_unwind, AssertUnwindSafe};

/// Status codes are the whole error contract across the boundary.
#[repr(i32)]
pub enum Status { Ok = 0, InvalidArg = 1, InvalidUtf8 = 2, BufferTooSmall = 3, Panic = 99 }

/// Counts whitespace-separated words in UTF-8 input.
///
/// # Safety
/// `input` must point to `len` readable bytes (it may be null when `len == 0`);
/// `out` must be valid for one `u64` write.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn nc_word_count(input: *const u8, len: usize, out: *mut u64) -> Status {
    if out.is_null() || (input.is_null() && len != 0) { return Status::InvalidArg; }
    // SAFETY: non-null (or len == 0) and the caller guarantees `len` readable bytes.
    let bytes = if len == 0 { &[][..] } else { unsafe { std::slice::from_raw_parts(input, len) } };
    let Ok(text) = std::str::from_utf8(bytes) else { return Status::InvalidUtf8 };
    match catch_unwind(AssertUnwindSafe(|| text.split_whitespace().count() as u64)) {
        // SAFETY: `out` checked non-null; the caller guarantees it is writable.
        Ok(n) => { unsafe { out.write(n) }; Status::Ok }
        Err(_) => Status::Panic,
    }
}

/// Opaque handle owned by the caller until `nc_index_free`.
pub struct Index { words: Vec<Box<str>> }

#[unsafe(no_mangle)]
pub extern "C" fn nc_index_new() -> *mut Index {
    Box::into_raw(Box::new(Index { words: Vec::new() }))
}

/// # Safety
/// `idx` must come from `nc_index_new` and not be freed yet; null is ignored.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn nc_index_free(idx: *mut Index) {
    if !idx.is_null() {
        // SAFETY: created by Box::into_raw in nc_index_new, freed exactly once (caller contract).
        drop(unsafe { Box::from_raw(idx) });
    }
}
```

- `#[unsafe(no_mangle)]` and `unsafe extern` blocks are required in edition 2024 *(verified)*.
- An export that dereferences a pointer argument is an `unsafe extern "C" fn` with a `# Safety` section;
  a *safe* `extern "C" fn` taking a raw pointer and dereferencing it is unsound.
- `Cargo.toml`: `[lib] crate-type = ["cdylib"]` (plus `"rlib"` so Rust tests and benches can use the
  crate), `[profile.release] panic` stays `"unwind"`.
- Generate the C header with `cbindgen` (0.29) for C/C++ consumers; `csbindgen` (1.9) can generate C#
  `DllImport` declarations, but hand-written `LibraryImport` signatures (below) give the AOT-friendly
  source-generated marshalling and `Span` parameters.

## 3. .NET (`LibraryImport`) — verified sample

The C# side of the exports above (plus an upper-casing function using the two-call buffer protocol).
Verified on .NET 10: correct results, `BufferTooSmall` → retry with the reported size, `SafeHandle` frees
the index, invalid UTF-8 returns a status *(verified)*.

```csharp
using System.Runtime.InteropServices;
using System.Text;

internal enum Status { Ok = 0, InvalidArg = 1, InvalidUtf8 = 2, BufferTooSmall = 3, Panic = 99 }

internal sealed class IndexHandle : SafeHandle
{
    public IndexHandle() : base(IntPtr.Zero, ownsHandle: true) { }
    public override bool IsInvalid => handle == IntPtr.Zero;
    protected override bool ReleaseHandle() { Native.IndexFree(handle); return true; }
}

internal static partial class Native
{
    private const string Lib = "nativecore";   // libnativecore.so / nativecore.dll / libnativecore.dylib

    [LibraryImport(Lib, EntryPoint = "nc_word_count")]
    internal static partial Status WordCount(ReadOnlySpan<byte> input, nuint len, out ulong count);

    [LibraryImport(Lib, EntryPoint = "nc_upper")]
    internal static partial Status Upper(ReadOnlySpan<byte> input, nuint len, Span<byte> dst, nuint cap, out nuint written);

    [LibraryImport(Lib, EntryPoint = "nc_index_new")]
    internal static partial IndexHandle IndexNew();

    [LibraryImport(Lib, EntryPoint = "nc_index_free")]
    internal static partial void IndexFree(IntPtr idx);
}

// usage
var utf8 = Encoding.UTF8.GetBytes(text);
if (Native.WordCount(utf8, (nuint)utf8.Length, out var words) != Status.Ok) throw new InvalidOperationException();

Span<byte> small = stackalloc byte[256];
var st = Native.Upper(utf8, (nuint)utf8.Length, small, (nuint)small.Length, out var needed);
if (st == Status.BufferTooSmall)
{
    var buf = new byte[(int)needed];           // or ArrayPool<byte>.Shared.Rent
    st = Native.Upper(utf8, (nuint)utf8.Length, buf, (nuint)buf.Length, out needed);
}
```

- `LibraryImport` (source-generated, trim/AOT-safe) over `DllImport`. `Span`/`ReadOnlySpan<byte>`
  parameters are pinned for the call duration, no copy. `AllowUnsafeBlocks` is required in the csproj
  (SYSLIB1062 otherwise).
- **UTF-16 text:** `ReadOnlySpan<char>` parameters fail with SYSLIB1051 unless the assembly disables
  runtime marshalling *(verified)*. Pass `MemoryMarshal.Cast<char, ushort>(span)` and take `*const u16`
  on the Rust side (`String::from_utf16` or keep `&[u16]` when output must stay UTF-16, e.g. split
  surrogates).
- **Empty spans** arrive as a null pointer (`default`) or a non-null one (`Array.Empty<T>()`,
  `new T[0]`) *(verified)*: exports must accept any pointer when the length is 0 and never dereference it.
- **Lists of records with strings:** struct of arrays plus offsets. `ids: *const i32`, `nets: *const f64`
  (n each), all strings concatenated in one `*const u16`/`*const u8` buffer with `offsets: *const u32`
  (n + 1 entries, `text[offsets[i]..offsets[i+1]]`). One copy on the managed side into pooled arrays
  (`ArrayPool<T>`), zero per-item allocations, one call. Fixed-size records without strings:
  `#[repr(C)]` struct ↔ `[StructLayout(LayoutKind.Sequential)]` struct array.
- Map Rust `usize` ↔ `nuint`, `u64` ↔ `ulong`, `i32` ↔ `int`, `bool` ↔ `[MarshalAs(UnmanagedType.U1)]
  bool` (or use `byte`), `#[repr(i32)]` enums ↔ C# enums.
- Rust must never keep a pointer into a managed buffer after the call returns (the GC moves objects);
  copy what it needs to keep.
- `[SuppressGCTransition]` only for very short calls that never block, allocate much, or call back
  (~0.5 ns saved per call *(measured)*).
- Packaging: put the native binaries under `runtimes/<rid>/native/` in the NuGet package (`linux-x64`,
  `linux-arm64`, `win-x64`, `osx-arm64`, …); the runtime resolves them by RID. For containers, build the
  Rust library in a stage of the same Dockerfile (`noobit:docker`).
- An in-process Rust crash (abort, stack overflow, UB) takes the whole ASP.NET Core process down. If the
  library processes untrusted input and isn't fuzzed and Miri-checked, consider an out-of-process worker
  instead.

## 4. Python (PyO3 + maturin)

PyO3 0.30 / maturin 1.16 *(verified)*:

```rust
use pyo3::exceptions::PyValueError;
use pyo3::prelude::*;

/// Releases the GIL (attached thread state) while scanning.
#[pyfunction]
fn word_count(py: Python<'_>, text: &str) -> usize {
    py.detach(|| text.split_whitespace().count())
}

#[pyfunction]
fn checked_sum(values: Vec<i64>) -> PyResult<i64> {
    values.iter().try_fold(0i64, |acc, &v| {
        if v < 0 { return Err(PyValueError::new_err(format!("negative value {v}"))); }
        acc.checked_add(v).ok_or_else(|| PyValueError::new_err("overflow"))
    })
}

#[pymodule]
mod mylib {
    #[pymodule_export]
    use super::{checked_sum, word_count};
}
```

```toml
# Cargo.toml
[lib]
crate-type = ["cdylib"]
[dependencies]
pyo3 = { version = "0.30", features = ["extension-module"] }
```

```toml
# pyproject.toml
[build-system]
requires = ["maturin>=1.16,<2"]
build-backend = "maturin"
[project]
name = "mylib"
requires-python = ">=3.10"
dynamic = ["version"]     # maturin refuses to build without a version source (verified)
```

- `maturin develop --release` into a virtualenv for local work; `maturin build --release` for wheels;
  `abi3-py310` feature for one wheel across Python versions (at some speed cost).
- `py.detach(|| …)` (renamed from `allow_threads` in PyO3 0.26) for any long Rust work so other Python
  threads run; the closure can't touch Python objects. `Python::attach` replaces `with_gil`.
- `&str` arguments borrow from Python `str` without copying when possible; `Vec<T>` arguments copy and
  convert each element (fine for batches, slow for millions of items). Use the buffer protocol / `numpy`
  crate (`PyReadonlyArray1<f64>`) for large numeric arrays: zero-copy views.
- Return Rust-owned data as `#[pyclass]` objects when Python should hold it; give them Python-friendly
  `__repr__`, iteration, and context-manager methods as needed.
- Free-threaded Python (3.13t/3.14t): declare support with `#[pymodule(gil_used = false)]` only after
  checking every shared state is thread-safe.
- Panics → `PanicException` (`BaseException` subclass): return `PyResult` errors for anything the
  caller should handle.

## 5. Node.js (napi-rs)

napi 3.17 / napi-derive 3.8 *(verified)*:

```rust
use napi::bindgen_prelude::*;
use napi_derive::napi;

#[napi]
pub fn sum_buffer(data: &[u8]) -> u32 { data.iter().map(|&b| u32::from(b)).sum() }   // Buffer, no copy

#[napi(catch_unwind)]   // without it, a panic aborts the Node process (verified)
pub fn checked_div(a: i32, b: i32) -> Result<i32> {
    a.checked_div(b).ok_or_else(|| Error::new(Status::InvalidArg, "division by zero"))
}
```

- `build.rs` with `napi_build::setup()`; build with `@napi-rs/cli` (`napi build --release --platform`),
  which also generates the `.d.ts` typings and per-platform npm packages.
- JS names are camelCased automatically (`checked_div` → `checkedDiv`); `Result` errors become JS
  exceptions with `code` = the `Status` (e.g. `InvalidArg`) *(verified)*.
- `&[u8]`/`Buffer`/typed arrays avoid copies; `String` arguments copy (UTF-16 → UTF-8).
- Long work: `AsyncTask` (runs on libuv's thread pool, returns a Promise) or `async fn` with the `tokio_rt`
  feature; never block the event loop.
- Put `catch_unwind` on every exported function that can panic, or guarantee it can't (no indexing,
  no `unwrap` on input).

## 6. C and C++

- **Rust calls C**: `bindgen` (0.73) generates `unsafe extern "C"` declarations from headers at build
  time (`build.rs`); wrap them in a safe module that upholds the C library's contract (lifetimes of
  returned pointers, thread-safety, who frees). Link with `cc` (build C sources) or `pkg-config`.
- **C/C++ calls Rust**: C ABI exports as in §2, header generated by `cbindgen`, a `staticlib` or `cdylib`.
- **C++ both ways**: `cxx` for a safe bridge with shared types (`CxxString`, `UniquePtr`, `CxxVector`)
  checked on both sides; `autocxx` for larger existing C++ APIs.
- Incremental C → Rust migration: replace one module at a time behind its existing header; keep the C
  test suite running against the Rust implementation (it is the differential test).
- Never let a C++ exception unwind into Rust or a Rust panic into C++ unless both sides use the
  `"C-unwind"` ABI deliberately.

## 7. Packaging native libraries

| Host | Format | Targets |
|---|---|---|
| .NET | NuGet with `runtimes/<rid>/native/<lib>` | `x86_64-unknown-linux-gnu`, `aarch64-unknown-linux-gnu`, `x86_64-pc-windows-msvc`, `aarch64-apple-darwin`, musl targets for Alpine (`linux-musl-x64`) |
| Python | Wheels per platform (`manylinux_2_28`, `musllinux`, macOS universal2, Windows) via `maturin build` / `maturin-action` | Same set; `abi3` reduces the matrix |
| Node | Per-platform npm packages generated by `@napi-rs/cli` | Same set |

- Build Linux glibc binaries against an old enough glibc (manylinux containers, or `cargo zigbuild
  --target x86_64-unknown-linux-gnu.2.28`) so they load on older distributions.
- Strip or split debug info for distribution (`strip = "debuginfo"`), keep the symbols for crash analysis.
- Release builds of native libraries: `lto = "fat"`, `codegen-units = 1`, **`panic = "unwind"`**.

## 8. Testing the boundary

- Rust-side unit tests call the `extern` functions directly (the crate is also an `rlib`), including
  null pointers, zero lengths, invalid UTF-8, too-small buffers, and freeing null.
- Host-side integration tests (xUnit / pytest / node:test) cover marshalling, ownership (handle freed
  exactly once; run under the host's leak checks), threading, and error mapping.
- Run the Rust side under Miri (pure Rust tests) and the host tests under AddressSanitizer for leaks and
  use-after-free across the boundary.
- Differential tests against the implementation the library replaces (porting.md §4) run from the host,
  through the real boundary.
