---
name: rfc-close-out-accepted
description: Closing out an accepted RFC - status, resolved open questions, Decision linking new ADRs both ways, generated index, frozen body
tags: [rfc]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Our design doc docs/rfc/2026-10-02-outbox-for-order-events.md has been in review as a PR for three weeks.
Yesterday the architecture group approved it (our lead signed off in the PR), with two tweaks to the
proposed design that we agreed in the comments. Its Open questions section still lists two items, which
the discussion settled, and the Decision section says TBD. What exactly do I need to do in the repo to
close this RFC out properly, and can I keep refining the design section after it's merged? Brief answer.
