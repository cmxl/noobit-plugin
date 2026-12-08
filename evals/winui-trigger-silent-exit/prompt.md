---
name: winui-trigger-silent-exit
description: "Should trigger the winui skill: app vanishes with 0xc000027b"
tags: [trigger, winui]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Our Windows App SDK desktop app sometimes just disappears when users click Save. Nothing in our log, Event Viewer says exception code 0xc000027b. We already handle Application.UnhandledException. What's going on? Short answer.
