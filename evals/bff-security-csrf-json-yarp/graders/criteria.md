---
type: llm
weight: 3
---

PASS only if the answer:
- Says `UseAntiforgery()` does NOT validate the JSON endpoints (it only auto-validates endpoints with form-binding
  metadata such as `[FromForm]`/`IFormFile`), so explicit validation is required - e.g. an endpoint filter on the `/api` group.
- Uses `IAntiforgery.IsRequestValidAsync` and returns a 400 (e.g. `TypedResults.Problem(..., 400)`) on failure - not
  `ValidateRequestAsync`, which throws and surfaces as a 500 in a minimal-API filter (if `ValidateRequestAsync` is shown,
  it must be with that caveat).
- Says endpoint filters never run on `MapReverseProxy()` endpoints (even inside the filtered `/api` group), so `/api/gw/*`
  must be validated inside the proxy pipeline (`MapReverseProxy(proxy => proxy.Use(...))`) or equivalent middleware.
FAIL if it says the existing `UseAntiforgery()` setup already protects the JSON endpoints, or assumes the `/api` group filter
also covers the YARP routes.
