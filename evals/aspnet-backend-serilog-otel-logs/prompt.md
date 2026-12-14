---
name: aspnet-backend-serilog-otel-logs
description: "OTLP export next to Serilog: logs via Serilog.Sinks.OpenTelemetry with service.name, not builder.Logging.AddOpenTelemetry; trace context instead of a correlation-id middleware"
tags: [aspnet-backend]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Our ASP.NET Core 10 API (orders-api) already logs with Serilog (`builder.Services.AddSerilog(...)`, console sink).
We now run an OpenTelemetry collector and want traces, metrics and logs all exported over OTLP so we can jump
from a trace to its logs. The team also asked for a small middleware that reads/creates an `X-Correlation-Id`
header and pushes it into the log context, so we can find all log lines of one request. Show the Program.cs
wiring (and the middleware if you think we need it). Brief answer.
