---
type: llm
weight: 3
---

PASS only if the answer:
- Explains the 400 by the client's default `http://localhost` base address: the BFF cookies (antiforgery /
  `XSRF-TOKEN` / session) are `Secure`, so the client never sends them back over http and antiforgery
  validation fails - fix with `CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new
  Uri("https://localhost"), ... })` (ideally also `AllowAutoRedirect = false`).
- Rejects the EF Core InMemory provider (and SQLite in-memory) as the test database and instead shares the
  container(s) across classes via a collection fixture (`ICollectionFixture` + `[Collection]`) or an xUnit v3
  assembly fixture - start and migrate once - and resets data between tests with Respawn.
- Explains the 429s: under WebApplicationFactory every request has the same remote IP and the same test user,
  so the whole suite shares one rate-limit partition - raise the limits in the fixture's configuration (e.g.
  `UseSetting("RateLimiting:...:PermitLimit", ...)`) and keep one dedicated test with production limits that
  asserts the 429.
FAIL if it attributes the 400 only to a missing/incorrect header or token, accepts InMemory/SQLite as the
fix for speed, or "fixes" the 429s by disabling rate limiting or adding retries/delays.
