---
type: llm
weight: 3
---

PASS only if the answer:
- Replaces save-then-publish with an outbox: the event row is written in the same DB transaction as the order, and a
  background dispatcher publishes it with publisher confirms and marks it sent only after the confirm.
- Rejects the check-then-handle dedupe (two concurrent redeliveries both pass `AnyAsync`): the inbox row keyed on the
  message id (per consumer, e.g. PK `(message_id, consumer)`) is inserted in the SAME transaction as the shipment write, and
  a unique-key violation / `ON CONFLICT DO NOTHING` means "already processed" -> ack.
- Replaces `requeue: true` with `nack(requeue: false)` into a dead-letter-based retry tier (TTL retry queue back to the work
  queue), counts attempts (e.g. from the `x-death` header) and after a few attempts (~3) parks the message in a DLQ - and
  does not claim the quorum queue's delivery limit will stop the `requeue: true` loop (on 4.3 nack returns don't count
  toward it).
FAIL if it keeps `requeue: true`, relies on the quorum delivery limit as the fix for the hot loop, or keeps a
check-then-insert dedupe outside the handler's transaction.
