---
name: data-access-outbox-retry-seam
description: "EF Core + Dapper outbox write under EnableRetryOnFailure: EF's connection/transaction inside the execution strategy, Add and message id outside, acceptAllChangesOnSuccess: false"
tags: [data-access]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

ASP.NET Core 10 API, EF Core 10 with Npgsql, plus Dapper for the outbox insert. We just added
`npgsql => npgsql.EnableRetryOnFailure()` to our `UseNpgsql(...)` call and now `PlaceAsync` throws an
InvalidOperationException at `BeginTransactionAsync`. Separately, in a chaos test before that change, a few
outbox messages were published for orders that don't exist in the database.

```csharp
public sealed class OrderService(AppDbContext db, NpgsqlDataSource dataSource)
{
    public async Task PlaceAsync(Order order, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);

        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            "INSERT INTO outbox_messages (id, type, payload) VALUES (@Id, @Type, @Payload)",
            new { Id = Guid.CreateVersion7(), Type = "order.created", Payload = JsonSerializer.Serialize(order) });

        await tx.CommitAsync(ct);
    }
}
```

How should `PlaceAsync` look so it works with retries and the order and its outbox row are saved together?
Brief answer.
