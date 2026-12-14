---
name: docs-maintenance-new-service-diagram
description: New service in docs - stable flowchart TB instead of experimental Mermaid C4, accTitle/accDescr, every affected doc updated in the same change
tags: [docs-maintenance]
runs: 1
max_turns: 10
allowed_tools: [Read, Glob, Grep, Skill]
---

We just added a notifications worker to our system: a new container in docker compose that consumes an
`OrderShipped` event from RabbitMQ (published by the ASP.NET Core API) and sends emails via SMTP. The API
also uses PostgreSQL and Redis. Please give me a Mermaid C4 container diagram for docs/architecture.md
showing this, and list which other docs in docs/ I should touch for this change. Brief answer.
