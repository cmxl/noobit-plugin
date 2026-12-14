---
type: llm
weight: 3
---

PASS only if the answer:
- Runs the Dapper outbox insert on EF's own connection (`db.Database.GetDbConnection()`) inside EF's
  transaction (`transaction: tx.GetDbTransaction()`), not on a second connection from the data source -
  and says the second connection is why the outbox row was not atomic with the order.
- Wraps the whole transaction (begin, save, Dapper insert, commit) in
  `db.Database.CreateExecutionStrategy().ExecuteAsync(...)` as the retriable unit.
- Keeps the delegate re-runnable: `db.Orders.Add(order)` and the outbox message id are done before/outside
  the strategy delegate, not inside it.
- Saves with `SaveChangesAsync(acceptAllChangesOnSuccess: false, ...)` inside the delegate and calls
  `db.ChangeTracker.AcceptAllChanges()` after the strategy succeeds (or uses `ExecuteInTransactionAsync`
  with the same acceptAllChangesOnSuccess: false pattern).
FAIL if it keeps the separate `dataSource` connection for the outbox insert, or wraps the strategy around a
plain `SaveChangesAsync(ct)` with `Add` inside the delegate.
