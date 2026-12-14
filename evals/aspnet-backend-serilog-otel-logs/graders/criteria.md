---
type: llm
weight: 2
---

PASS only if the answer:
- Ships logs to OTLP through Serilog's own sink (`Serilog.Sinks.OpenTelemetry`, `.WriteTo.OpenTelemetry(...)`), and does
  NOT add `builder.Logging.AddOpenTelemetry(...)` next to Serilog (or, if it mentions it, says Serilog doesn't forward to
  other logger providers by default so those logs go nowhere unless `writeToProviders: true`).
- Sets `service.name` on the Serilog OTLP sink explicitly (e.g. `ResourceAttributes["service.name"] = "orders-api"`) so the
  logs join the traces/metrics of the same service, in addition to `ConfigureResource(r => r.AddService(...))` for the OTel SDK.
- Pushes back on the custom `X-Correlation-Id` middleware: W3C trace context (`traceparent`, `Activity.Current`) already is
  the correlation id - Serilog captures trace/span ids on every event and the OTLP sink exports them.
FAIL if it routes logs via `builder.Logging.AddOpenTelemetry()` while Serilog is the logger, or builds the correlation-id
middleware as the way to join logs to traces.
