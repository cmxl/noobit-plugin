---
name: mssql-rewrite-equivalence
description: "Prove a rewritten T-SQL query returns identical data: count, sp_describe_first_result_set with params, duplicate- and NULL-safe cell diff, no checksum-as-proof"
tags: [mssql]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

I rewrote a slow report query on SQL Server 2022 (the app sends `@from datetime2` and `@sku varchar(20)`).
Old:

```sql
SELECT c.Region, o.Status, o.ShippedAt
FROM dbo.Orders o
JOIN dbo.Customers c ON c.Id = o.CustomerId
WHERE o.CreatedAt >= @from
  AND o.Id IN (SELECT ol.OrderId FROM dbo.OrderLines ol WHERE ol.Sku = @sku);
```

New:

```sql
SELECT c.Region, o.Status, o.ShippedAt
FROM dbo.Orders o
JOIN dbo.Customers c ON c.Id = o.CustomerId
WHERE o.CreatedAt >= @from
  AND EXISTS (SELECT 1 FROM dbo.OrderLines ol WHERE ol.OrderId = o.Id AND ol.Sku = @sku);
```

`ShippedAt` is nullable and many orders share the same Region/Status. Before I ship it, how do I verify
in SQL that the new query returns exactly the same data as the old one? Brief answer.
