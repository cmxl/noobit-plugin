# Project setup: Cargo, toolchain, lints, CI, containers

Everything here was checked against rustc/cargo 1.100.1 (December 2026). The lint list compiles without
"unknown lint" warnings, and `build.warnings`, `[lints.cargo]` and the dependency cooldown were exercised
*(verified)*.

## Contents

1. Layout
2. Toolchain pinning and MSRV
3. `Cargo.toml` (workspace)
4. Lints
5. Profiles
6. `.cargo/config.toml`
7. `deny.toml`
8. Tests, benches, docs
9. CI (Azure DevOps)
10. Containers
11. Release builds and cross-compilation

## 1. Layout

```
repo/
├── Cargo.toml            # [workspace] + shared deps/lints/profiles
├── Cargo.lock            # committed, always
├── rust-toolchain.toml
├── deny.toml
├── .cargo/config.toml
├── crates/
│   ├── core/             # pure logic, #![forbid(unsafe_code)], no I/O
│   ├── ffi/              # cdylib boundary (if any), the only crate with unsafe
│   └── cli/ or service/  # binary: I/O, config, telemetry, allocator choice
├── benches/ or crates/*/benches/
└── fuzz/                 # cargo fuzz targets (own workspace, excluded from the main one)
```

- Logic in a library crate with no I/O so it is testable, benchable and fuzzable; binaries are thin.
- Single-crate projects are fine until compile times or boundaries argue for more (language.md §11).

## 2. Toolchain pinning and MSRV

```toml
# rust-toolchain.toml (applications and services: exact, bumped on purpose)
[toolchain]
channel = "1.100"
components = ["rustfmt", "clippy"]
profile = "minimal"
```

- Applications pin the toolchain so CI, Docker and developers build with the same compiler; bump it like
  a dependency (PR, full CI, benchmarks). A `1.100` channel picks the latest 1.100.x patch.
- Libraries declare `rust-version` (MSRV) in `Cargo.toml` and test it in CI; the resolver then prefers
  dependency versions compatible with it ("Locking … to highest Rust 1.100.1 compatible versions"
  *(verified)*).
- Nightly only in separate CI jobs for Miri, sanitizers and fuzzing (`cargo +nightly …`), never for the
  shipped build.

## 3. `Cargo.toml` (workspace)

```toml
[workspace]
resolver = "3"
members = ["crates/*"]

[workspace.package]
edition = "2024"
rust-version = "1.100"
license = "MIT"

[workspace.dependencies]
anyhow = "1.0"
thiserror = "2.0"
serde = { version = "1.0", features = ["derive"] }
serde_json = "1.0"
tokio = { version = "1.54", features = ["rt-multi-thread", "macros", "signal", "time"] }
tracing = "0.1"
rayon = "1.12"
mimalloc = "0.1"
foldhash = "0.2"
criterion = "0.8"
proptest = "1.12"

[workspace.lints]   # see §4

# crates/core/Cargo.toml
[package]
name = "core"
version = "0.1.0"
edition.workspace = true
rust-version.workspace = true

[dependencies]
thiserror.workspace = true

[lints]
workspace = true
```

- Version requirements are caret ranges by default (`"1.0"` = `>=1.0, <2`); `Cargo.lock` pins exact
  versions. Never `*`, never git branches (pin `rev`).
- `default-features = false` on dependencies whose defaults you don't need (smaller builds, fewer
  transitive crates). Edition-2024 workspace members can override an inherited dependency's
  `default-features` (Cargo 1.99).
- `resolver = "3"` (the edition-2024 default) makes resolution MSRV-aware.

## 4. Lints

```toml
[workspace.lints.rust]
unsafe_op_in_unsafe_fn = "deny"
missing_debug_implementations = "warn"
unreachable_pub = "warn"
unused_qualifications = "warn"

[workspace.lints.clippy]
all = { level = "warn", priority = -1 }
pedantic = { level = "warn", priority = -1 }
# pedantic lints that are noise for most code
module_name_repetitions = "allow"
must_use_candidate = "allow"
missing_errors_doc = "allow"
# safety
undocumented_unsafe_blocks = "deny"
multiple_unsafe_ops_per_block = "deny"
# correctness/robustness
unwrap_used = "warn"
expect_used = "warn"          # allow in tests: #[cfg_attr(test, allow(clippy::unwrap_used, clippy::expect_used))]
cast_possible_truncation = "warn"
cast_sign_loss = "warn"
dbg_macro = "warn"
todo = "warn"
print_stdout = "warn"         # libraries/services: use tracing; allow in CLIs
# performance
large_types_passed_by_value = "warn"
large_stack_arrays = "warn"
rc_buffer = "warn"
format_push_string = "warn"
inefficient_to_string = "warn"
needless_collect = "warn"
redundant_clone = "warn"

[workspace.lints.cargo]
unused_dependencies = "warn"   # Cargo 1.100+
```

- `priority = -1` on groups so individual lints override them.
- Suppress locally with `#[expect(clippy::lint_name, reason = "…")]`; it warns when the suppression is no
  longer needed.
- Crates without unsafe: `#![forbid(unsafe_code)]` in `lib.rs`/`main.rs` (or `unsafe_code = "forbid"` in
  that crate's own `[lints.rust]` when the crate doesn't inherit workspace lints).
- CI fails on warnings via `build.warnings = "deny"` (Cargo 1.97+, `CARGO_BUILD_WARNINGS=deny`) rather
  than `RUSTFLAGS=-Dwarnings`, which changes the compiler flags and invalidates the build cache.

## 5. Profiles

```toml
[profile.release]
lto = "fat"
codegen-units = 1
debug = "line-tables-only"
# panic = "abort"           # binaries that never catch panics; NEVER for cdylibs behind FFI
# overflow-checks = true    # where wrong is worse than ~a few % slower

[profile.profiling]
inherits = "release"
debug = true

[profile.dev.package."*"]
opt-level = 2               # fast dependencies in debug builds; your crates stay quick to compile

[profile.bench]
inherits = "release"
```

- `cargo build --release` for shipping, `--profile profiling` for samply/perf, `cargo bench` uses
  `bench`.
- Measure the profile change itself: `lto = "fat"` + `codegen-units = 1` usually gives a few to 20 %
  on CPU-bound code and costs build time; drop to `"thin"` if release builds get too slow.

## 6. `.cargo/config.toml`

```toml
[build]
# warnings = "deny"   # set in CI via CARGO_BUILD_WARNINGS=deny instead, so local builds stay usable

[registry]
global-min-publish-age = "7 days"   # dependency cooldown (Cargo 1.100+), see safety.md §8

# Only for binaries deployed to a known CPU fleet (never `native` in CI artifacts):
# [target.x86_64-unknown-linux-gnu]
# rustflags = ["-C", "target-cpu=x86-64-v3"]
```

## 7. `deny.toml`

```toml
[graph]
all-features = true

[advisories]
version = 2
yanked = "deny"

[licenses]
version = 2
allow = ["MIT", "Apache-2.0", "Apache-2.0 WITH LLVM-exception", "BSD-2-Clause", "BSD-3-Clause", "ISC", "Unicode-3.0", "Zlib"]

[bans]
multiple-versions = "warn"
wildcards = "deny"

[sources]
unknown-registry = "deny"
unknown-git = "deny"
```

Check `cargo deny init` output for the current schema before copying; adjust the license allow-list to
the organization's policy.

## 8. Tests, benches, docs

- Unit tests in `#[cfg(test)] mod tests` beside the code; integration tests in `tests/` against the public
  API; doc examples compile and run (`cargo test --doc`).
- `cargo nextest run` (0.9) as the runner: parallel per test, better output, retries for flaky
  detection, JUnit output for CI (`[profile.ci.junit]` in `.config/nextest.toml`). It doesn't run doc
  tests: run `cargo test --doc` separately.
- Property tests (`proptest`) for invariants and round-trips; snapshot tests (`insta`) for large
  outputs; differential tests for ports (porting.md).
- Coverage: `cargo llvm-cov nextest` (LLVM source-based coverage, Cobertura/LCOV output).
- Benchmarks in `benches/` with criterion (`harness = false`); fixtures committed or generated.

## 9. CI (Azure DevOps)

There are no first-party Rust tasks; install with rustup in a script step. Matches `noobit:ci-pipelines`
conventions (pinned agent image, `Cache@2`, PR validation runs build + test only).

```yaml
pool: { vmImage: ubuntu-24.04 }

variables:
  CARGO_HOME: $(Pipeline.Workspace)/.cargo
  CARGO_TERM_COLOR: always
  CARGO_BUILD_WARNINGS: deny
  CARGO_INCREMENTAL: '0'

steps:
- script: |
    curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh -s -- -y --profile minimal --default-toolchain none
    echo "##vso[task.prependpath]$(CARGO_HOME)/bin"
  displayName: Install rustup
- task: Cache@2
  inputs:
    key: 'cargo | "$(Agent.OS)" | rust-toolchain.toml | Cargo.lock'
    restoreKeys: 'cargo | "$(Agent.OS)"'
    path: $(CARGO_HOME)/registry
  displayName: Cache cargo registry
- task: Cache@2
  inputs:
    key: 'target | "$(Agent.OS)" | rust-toolchain.toml | Cargo.lock'
    restoreKeys: 'target | "$(Agent.OS)"'
    path: target
  displayName: Cache target
- script: rustup show active-toolchain || rustup toolchain install   # installs what rust-toolchain.toml pins
  displayName: Toolchain
- script: cargo fmt --all --check
  displayName: Format
- script: cargo clippy --workspace --all-targets --all-features --locked
  displayName: Clippy
- script: |
    cargo install cargo-nextest --locked
    cargo nextest run --workspace --all-features --locked --profile ci
    cargo test --doc --workspace --locked
  displayName: Test
- script: |
    cargo install cargo-deny --locked
    cargo deny check
  displayName: Supply chain
```

- Separate (scheduled or PR-label) jobs: `cargo +nightly miri test -p <crate-with-unsafe>`, fuzzing for
  a fixed time budget, benchmarks on a dedicated agent (gungraun for stable instruction counts), MSRV
  check for libraries (`cargo +<msrv> check`).
- Prefer prebuilt tool binaries (`cargo binstall` or release archives) over `cargo install` once the job
  works, to save minutes per run.
- Publish test results (`PublishTestResults@2` with nextest's JUnit file) and coverage like the .NET
  jobs.

## 10. Containers

Matches `noobit:docker`: exact tag for the toolchain (same version as `rust-toolchain.toml`), BuildKit
cache mounts, non-root runtime, no shell in the final image.

```dockerfile
# syntax=docker/dockerfile:1
FROM rust:1.100-slim-trixie AS build        # verify the tag on Docker Hub; must match rust-toolchain.toml
WORKDIR /src
COPY . .
RUN --mount=type=cache,id=cargo-registry,target=/usr/local/cargo/registry \
    --mount=type=cache,id=cargo-target,target=/src/target \
    cargo build --release --locked --bin service \
 && cp target/release/service /service        # the target dir is a cache mount: copy the binary out

FROM gcr.io/distroless/cc-debian13:nonroot   # glibc + libgcc, non-root, no shell
COPY --from=build /service /service
USER nonroot
ENTRYPOINT ["/service"]
```

- Cache mounts keep the registry and incremental artifacts between builds even when `COPY . .`
  invalidates the layer. For CI runners without a persistent BuildKit cache, `cargo-chef` (0.1)
  splits dependency compilation into its own layer (`cargo chef prepare` → `cargo chef cook --release`)
  so the registry cache (`--cache-to type=registry`) carries it.
- Fully static binaries: `--target x86_64-unknown-linux-musl` (+ `mimalloc`, since musl's allocator is
  slow) into `FROM scratch` or `distroless/static`. Needs `musl-tools` in the build image and
  care with C dependencies (OpenSSL: prefer `rustls`).
- `HEALTHCHECK` can't run in distroless (no shell): probe `/health` externally, or add a tiny
  `--health-check` mode to the binary itself and use exec form.
- Set `RUST_LOG`/`RUST_BACKTRACE=1` via environment; log JSON to stdout (`tracing-subscriber` with the
  `json` feature) or export OTLP.

## 11. Release builds and cross-compilation

- `cargo build --release --locked`. Record `rustc -V` and the git commit in the binary (`build.rs` or
  `env!("CARGO_PKG_VERSION")` + a `GIT_SHA` env var at build time) and expose them in `--version` /
  a `/version` endpoint.
- Cross-compile with `cargo zigbuild` (0.25; also pins an older glibc: `--target
  x86_64-unknown-linux-gnu.2.28`) or `cross` (Docker-based). Windows MSVC and macOS targets build best on
  their own agents.
- Strip debug info from shipped artifacts (`strip = "debuginfo"` in a dist profile) and archive the
  unstripped binary or split DWARF for crash symbolication.
- Reproducibility: `--locked`, pinned toolchain, `--remap-path-prefix` (stable `--remap-path-scope` since
  1.95) to keep build paths out of binaries.
