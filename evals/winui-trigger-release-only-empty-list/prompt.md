---
name: winui-trigger-release-only-empty-list
description: "Should trigger the winui skill: ListView empty only in the published build"
tags: [trigger, winui]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

In our WinUI 3 app the ListView bound with x:Bind to an ObservableCollection from our ViewModel library works when debugging, but after dotnet publish -c Release the list is empty. Why? Short answer.
