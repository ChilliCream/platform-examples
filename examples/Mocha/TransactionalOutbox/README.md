# Transactional outbox and inbox with Postgres

Checkout saves an order for one lamp and sends `ReserveStock` to inventory over
RabbitMQ. Each service has its own Postgres database. Checkout stores the
command in an outbox, and inventory records every message it processes in an
inbox. The tests crash both services at the points where a message can get
lost or processed twice, and check what ends up in the databases and the queue.

## Run the tests

You need Docker and the .NET SDK from the repository's `global.json`.

```bash
dotnet test --project TransactionalOutbox.Tests
```

The tests start Postgres and RabbitMQ with Testcontainers. Every test gets its
own databases and its own RabbitMQ virtual host, starting with ten lamps in
stock.

## The code

`TransactionalOutbox.Shop` holds both services:

- [`Orders/Checkout.cs`](TransactionalOutbox.Shop/Orders/Checkout.cs) saves the
  order and stores the command in two ways: staged on the EF Core context, or
  sent while an explicit transaction is open.
- [`Orders/OrderServiceCollectionExtensions.cs`](TransactionalOutbox.Shop/Orders/OrderServiceCollectionExtensions.cs)
  routes `ReserveStock` to the `stock-reservations` queue through the Postgres
  outbox.
- [`Inventory/ReserveStockHandler.cs`](TransactionalOutbox.Shop/Inventory/ReserveStockHandler.cs)
  reserves the lamp and lowers the stock.
- [`Inventory/InventoryServiceCollectionExtensions.cs`](TransactionalOutbox.Shop/Inventory/InventoryServiceCollectionExtensions.cs)
  runs the handler in a transaction that also writes the inbox record.

## The tests

[`CheckoutTests`](TransactionalOutbox.Tests/CheckoutTests.cs) run with both
checkout patterns:

| Test | What happens | Result |
| --- | --- | --- |
| `PlaceOrder_Should_ReserveOneLamp_When_NothingFails` | Both services run. | One reservation, nine lamps. |
| `PlaceOrder_Should_KeepCommandInOutbox_When_OrderServiceCrashesAfterCommit` | Checkout commits, and the order service crashes before its outbox worker sends the command. | The order and one outbox message, nothing in the queue. |
| `OutboxWorker_Should_SendCommand_When_OrderServiceRestartsAfterCrash` | The order service starts again. | The outbox is empty, and the command waits in the queue. |

[`InventoryTests`](TransactionalOutbox.Tests/InventoryTests.cs):

| Test | What happens | Result |
| --- | --- | --- |
| `ReserveStock_Should_SkipRedelivery_When_InventoryCrashesAfterCommit` | Inventory commits the reservation and crashes before acknowledging the command. RabbitMQ delivers it again after the restart. | The inbox skips the redelivery: one reservation, nine lamps. |
| `ReserveStock_Should_ReserveOnRedelivery_When_InventoryCrashesBeforeCommit` | Inventory crashes before it commits, so the reservation and the inbox record roll back. | The redelivery reserves the lamp: one reservation, nine lamps. |

A crash in these tests ends the service without a graceful shutdown. Open
transactions roll back, and RabbitMQ requeues every command the service has not
acknowledged.
