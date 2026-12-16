---
name: rust-trigger-neg-polars-python
description: "Using a Rust-backed Python library (polars) from Python must not trigger the rust skill"
tags: [trigger, rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

In Python with polars 1.x, how do I group a DataFrame by "customer" and get the sum of "amount" and the
number of rows per group, sorted descending by the sum? Short answer.
