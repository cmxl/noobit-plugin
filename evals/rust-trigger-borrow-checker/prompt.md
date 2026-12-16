---
name: rust-trigger-borrow-checker
description: "A borrow-checker error should trigger the rust skill"
tags: [trigger, rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

My Rust method `fn refresh(&mut self) { for item in self.items.iter() { self.recompute(item); } }` fails with
"cannot borrow `*self` as mutable because it is also borrowed as immutable". `recompute` takes `&mut self`.
How do I fix this properly without cloning the whole Vec? Short answer.
