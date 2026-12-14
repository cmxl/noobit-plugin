---
name: bff-security-csrf-json-yarp
description: "Antiforgery for a cookie BFF: UseAntiforgery doesn't cover JSON endpoints (explicit IsRequestValidAsync filter on /api), and endpoint filters don't run on YARP routes"
tags: [bff-security]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Angular SPA + ASP.NET Core 10 on the same origin, cookie auth, minimal APIs under an `app.MapGroup("/api")` group.
For CSRF I added `builder.Services.AddAntiforgery(o => o.HeaderName = "X-XSRF-TOKEN")` and `app.UseAntiforgery()`,
and we write the token into a readable `XSRF-TOKEN` cookie so Angular's HttpClient sends the header. Some routes,
`/api/gw/*`, are forwarded with YARP (`MapReverseProxy()`) to an internal service. Are our JSON POST/PUT/DELETE
endpoints and the proxied routes CSRF-protected now? If not, what exactly is missing? Brief answer with the key code.
