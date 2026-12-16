---
name: rust-trigger-slow-counter
description: "A Rust program slower than the Python original should trigger the rust skill"
tags: [trigger, rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

I rewrote a Python word-frequency script in Rust (HashMap<String, usize>, println! for every result) and
it is barely faster than the Python version, even with cargo build --release. Where should I look first?
Short answer.
