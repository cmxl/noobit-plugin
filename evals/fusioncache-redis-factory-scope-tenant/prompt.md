---
name: fusioncache-redis-factory-scope-tenant
description: "FusionCache factory review: no request-scoped DbContext in a factory that can outlive the request, tenant id in the key (passed in, not ambient), cache DTOs not entities"
tags: [fusioncache-redis]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Multi-tenant ASP.NET Core app, FusionCache with Redis L2 + backplane. Our default entry options enable fail-safe,
`FactorySoftTimeout = 300ms` and `EagerRefreshThreshold = 0.8f`. Every so often the logs show
`ObjectDisposedException` / "A second operation was started on this context" from this service, but the endpoint
itself never fails. Can you review it?

```csharp
public sealed class OrderService(IFusionCache cache, AppDbContext db, ITenantAccessor tenant)
{
    public async Task<List<Order>> GetOpenOrdersAsync(CancellationToken ct) =>
        await cache.GetOrSetAsync<List<Order>>(
            "open-orders",
            async (_, token) => await db.Orders
                .Include(o => o.Lines)
                .Where(o => o.TenantId == tenant.TenantId && o.Status == OrderStatus.Open)
                .ToListAsync(token),
            token: ct);
}
```

List the problems and show the fixed method. Brief answer.
