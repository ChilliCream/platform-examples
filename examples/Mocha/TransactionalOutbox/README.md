# Transactional outbox and inbox with Postgres

Checkout saves an order for one lamp and sends `ReserveStock` to inventory.
The two services use separate Postgres databases and exchange the command over
RabbitMQ. Run each step yourself to see what was saved before each crash.

Run the commands from this directory with Docker Compose and the .NET SDK from
the repository’s `global.json`.

## Start Postgres and RabbitMQ

```bash
docker compose up -d --wait
dotnet run -- init
```

The `init` command creates both databases and seeds ten lamps. The checkout
commands below exit deliberately with code 42.

## Inspect checkout after a crash

```bash
dotnet run -- checkout-without-outbox
dotnet run -- status
```

Expect one order, zero pending commands, and ten lamps. Run another checkout,
this time with the outbox enabled.

```bash
dotnet run -- checkout-unit-of-work
dotnet run -- status
```

Expect two orders and one pending command. To use an explicit transaction
instead, run `checkout-explicit` in place of `checkout-unit-of-work`.

## Recover and redeliver the command

In one terminal, start inventory with the crash after its commit enabled.

```bash
dotnet run -- inventory-crash
```

Once inventory is running, start the outbox worker in a second terminal.

```bash
dotnet run -- outbox-worker
```

The worker sends the pending command. Inventory reserves a lamp and exits
before acknowledging the delivery. In the first terminal, restart inventory.

```bash
dotnet run -- inventory
```

Wait for the log entry showing that the inbox skipped the command. Run
`dotnet run -- status` in a separate terminal to see zero pending commands,
one inbox claim, one reservation, and nine lamps.

## Clean up

Stop both running services with Ctrl+C, then remove the sample’s containers
and stored data.

```bash
docker compose down --volumes
```
