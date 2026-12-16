---
name: rust-trigger-neg-csharp-span
description: "A pure C# performance question must not trigger the rust skill"
tags: [trigger, rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

In .NET 10, how do I parse comma-separated integers from a ReadOnlySpan<char> without allocating
substrings? Short answer with a code snippet.
