---
name: rabbitmq-messaging-outbox-inbox-retry
description: "Order -> shipping over RabbitMQ: outbox instead of save-then-publish, inbox row in the handler's transaction (no check-then-act), TTL retry tier + DLQ instead of requeue:true"
tags: [rabbitmq-messaging]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Orders service publishes `order.created`, shipping service consumes it (RabbitMQ 4.3, quorum queues, RabbitMQ.Client 7).
Three problems in production: after an orders-service crash an order never got a shipment; shipping occasionally creates
two shipments for one order; and one malformed message kept a shipping pod at 100% CPU for hours. Current code:

```csharp
// orders service
db.Orders.Add(order);
await db.SaveChangesAsync(ct);
await channel.BasicPublishAsync("orders.events", "order.created", mandatory: true, props, body, ct);

// shipping consumer
consumer.ReceivedAsync += async (_, ea) =>
{
    try
    {
        var id = ea.BasicProperties.MessageId!;
        if (!await db.ProcessedMessages.AnyAsync(m => m.MessageId == id, ct))
        {
            await shipments.CreateAsync(Deserialize(ea.Body.Span), ct);   // saves the shipment
            db.ProcessedMessages.Add(new ProcessedMessage(id));
            await db.SaveChangesAsync(ct);
        }
        await channel.BasicAckAsync(ea.DeliveryTag, false);
    }
    catch
    {
        await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true);
    }
};
```

What should we change for each problem? Brief answer.
