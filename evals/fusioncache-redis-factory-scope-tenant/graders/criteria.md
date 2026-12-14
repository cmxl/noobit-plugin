---
type: llm
weight: 3
---

PASS only if the answer:
- Explains that the factory can run after the request has ended (soft timeout lets it finish in the background, eager
  refresh runs it in the background), so it must not use the constructor-injected request-scoped `AppDbContext`; it creates
  its own context inside the factory via `IDbContextFactory<AppDbContext>` (`CreateDbContextAsync`) or an
  `IServiceScopeFactory` scope.
- Flags the key `"open-orders"` as a cross-tenant data leak and puts the tenant id in the key (e.g. `{tenant}:...` via a
  central `CacheKeys` helper), with the tenant id captured/passed in before the factory - not read from the ambient
  `ITenantAccessor` inside the factory.
- Caches a DTO/projection instead of EF entities with navigation properties (`Order` + `Include(o => o.Lines)`).
FAIL if it keeps the injected `DbContext` in the factory (e.g. only adds a lock or `AsNoTracking`), or leaves the key
without the tenant id.
