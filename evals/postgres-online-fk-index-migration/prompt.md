---
name: postgres-online-fk-index-migration
description: "FK + index on a busy large PostgreSQL table: CONCURRENTLY outside a transaction without IF NOT EXISTS, NOT VALID + VALIDATE, lock_timeout"
tags: [postgres]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

We're on PostgreSQL 17 with EF Core 10 (Npgsql) migrations. `orders` has ~200M rows and takes writes 24/7.
We need a foreign key `orders.customer_id -> customers.id` and an index on `orders.customer_id`. The
generated migration is just:

```csharp
migrationBuilder.CreateIndex(name: "ix_orders_customer_id", table: "orders", column: "customer_id");
migrationBuilder.AddForeignKey(name: "fk_orders_customers_customer_id", table: "orders",
    column: "customer_id", principalTable: "customers", principalColumn: "id");
```

Can we run this during the day? If not, what should the migration look like instead? Brief answer.
