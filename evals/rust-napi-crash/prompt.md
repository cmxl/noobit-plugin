---
name: rust-napi-crash
description: "napi-rs addon aborts Node on malformed input: panics abort by default, catch_unwind is opt-in and useless under panic=abort, fix the panic sources and return Result"
tags: [rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Our Node 22 API uses a small Rust addon (napi-rs 3) to parse sensor packets. Every few days the whole
Node process dies with "fatal runtime error … aborting" and exit code 134; the `try/catch` around the
call never fires. We wrapped the body in `std::panic::catch_unwind` last week, but it still crashes.

```rust
// Cargo.toml has:  [profile.release] lto = true, panic = "abort"
use napi_derive::napi;

#[napi]
pub fn parse_packet(data: &[u8]) -> Vec<u32> {
    std::panic::catch_unwind(|| {
        let count = data[0] as usize;
        let mut out = Vec::with_capacity(count);
        for i in 0..count {
            let off = 1 + i * 4;
            out.push(u32::from_le_bytes(data[off..off + 4].try_into().unwrap()));
        }
        out
    })
    .unwrap()
}
```

Why does it crash and what is the fix? Short answer with corrected code.
