---
name: rust-trigger-port-dotnet
description: "Rewriting a C# hot path in Rust and calling it from .NET should trigger the rust skill"
tags: [trigger, rust]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Our ASP.NET Core service spends 70 % of its CPU in a C# log-line parser. We want to rewrite just that
parser in Rust and call it from the service. What's the right way to structure the boundary? Short answer.
