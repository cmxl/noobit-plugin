---
name: dotnet-testing-bff-integration-fixture
description: "Integration tests against the cookie BFF: https base address for Secure cookies, shared Testcontainers fixture + Respawn instead of EF InMemory, rate-limit partition"
tags: [dotnet-testing]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
expected_outcome: >-
  400 explained by the default http://localhost base address (Secure BFF cookies are never resent over http) → BaseAddress https://localhost + AllowAutoRedirect=false; rejects EF InMemory/SQLite and shares the Postgres container via an ICollectionFixture (or assembly fixture) with migrations once and Respawn between tests; 429s explained by every TestServer request sharing one IP/test user → raise RateLimiting PermitLimits in the fixture with UseSetting, one dedicated test keeps production limits and asserts 429.
---

Integration tests for our ASP.NET Core API (cookie-based BFF auth with antiforgery, xUnit v3, Testcontainers Postgres). Three problems:

1. POSTs always come back 400, even though we send the antiforgery header:

```csharp
public sealed class OrdersApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Post_order_returns_201()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = factory.CreateClient();
        using var me = await client.GetAsync("/api/me", ct);
        var xsrf = me.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0])
            .Single(c => c.StartsWith("XSRF-TOKEN="))["XSRF-TOKEN=".Length..];
        client.DefaultRequestHeaders.Add("X-XSRF-TOKEN", Uri.UnescapeDataString(xsrf));

        var res = await client.PostAsJsonAsync("/api/orders", new { productId = 1, qty = 2 }, ct);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
    }
}
```

2. Every one of our ~20 test classes has its own `IClassFixture<ApiFactory>`, and `ApiFactory` starts a `PostgreSqlContainer` and runs migrations - the suite takes ages. A colleague suggests switching the tests to the EF Core InMemory provider.

3. Since the suite grew, random tests fail with 429.

What should we do? Brief answer.
