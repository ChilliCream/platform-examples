using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Mocha;
using Mocha.EntityFrameworkCore;
using Mocha.Inbox;
using Mocha.Outbox;
using Mocha.Transport.RabbitMQ;
using RabbitMQ.Client;

[assembly: MessagingModule("Inventory")]

if (args is not [var mode]
    || mode is not ("init" or "status" or "checkout-without-outbox" or "checkout-unit-of-work"
        or "checkout-explicit" or "outbox-worker" or "inventory-crash" or "inventory"))
{
    Console.WriteLine("""
        Usage: dotnet run -- <command>

        init                      Create both databases and seed ten lamps
        status                    Show orders, pending commands and reservations
        checkout-without-outbox   Exit after saving the order, before sending
        checkout-unit-of-work     Save an order and command, then exit
        checkout-explicit         Commit an order and command, then exit
        outbox-worker             Start dispatching pending commands
        inventory-crash           Reserve a lamp and exit before acknowledgement
        inventory                 Start inventory and handle redeliveries
        """);
    return;
}

var builder = Host.CreateApplicationBuilder();
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
builder.Services.AddDbContext<OrderDbContext>(options =>
    options.UseNpgsql("Host=127.0.0.1;Port=55432;Database=orders;Username=postgres;Password=walkthrough"));
builder.Services.AddDbContext<InventoryDbContext>(options =>
{
    options.UseNpgsql("Host=127.0.0.1;Port=55432;Database=inventory;Username=postgres;Password=walkthrough");
    if (mode is "inventory-crash")
    {
        options.AddInterceptors(new ExitAfterCommit());
    }
});

builder.Services.AddSingleton<IConnectionFactory>(_ => new ConnectionFactory
{
    HostName = "127.0.0.1",
    Port = 55672,
    UserName = "guest",
    Password = "guest"
});

if (mode is "inventory" or "inventory-crash")
{
    builder.Services
        .AddMessageBus()
        .Host(h => h.ServiceName("inventory"))
        .AddInventory()
        .AddEntityFramework<InventoryDbContext>(p =>
        {
            p.UseTransaction();
            p.UsePostgresInbox();
        })
        .AddRabbitMQ(t => t.Endpoint("stock-reservations").Handler<ReserveStockHandler>());
}
else if (mode is "checkout-unit-of-work" or "checkout-explicit" or "outbox-worker")
{
    builder.Services
        .AddMessageBus()
        .Host(h => h.ServiceName("orders"))
        .AddMessage<ReserveStock>(m => m.Send(r => r.ToQueue("stock-reservations")))
        .AddEntityFramework<OrderDbContext>(p => p.UsePostgresOutbox())
        .AddRabbitMQ();
}

using var host = builder.Build();
if (mode is "outbox-worker" or "inventory-crash" or "inventory")
{
    await host.StartAsync();
    Console.WriteLine($"{mode} is running.");
    await host.WaitForShutdownAsync();
    return;
}

await using var scope = host.Services.CreateAsyncScope();
var services = scope.ServiceProvider;
var orders = services.GetRequiredService<OrderDbContext>();
var inventory = services.GetRequiredService<InventoryDbContext>();
var cancellationToken = CancellationToken.None;

if (mode is "init")
{
    await orders.Database.EnsureCreatedAsync(cancellationToken);
    await inventory.Database.EnsureCreatedAsync(cancellationToken);
    if (!await inventory.Lamps.AnyAsync(cancellationToken))
    {
        inventory.Lamps.Add(new LampStock { Id = 1, Available = 10 });
        await inventory.SaveChangesAsync(cancellationToken);
    }

    return;
}

if (mode is "status")
{
    Console.WriteLine($"Orders: {await orders.Orders.CountAsync(cancellationToken)}");
    Console.WriteLine($"Pending commands: {await orders.Set<OutboxMessage>().CountAsync(cancellationToken)}");
    Console.WriteLine($"Inbox claims: {await inventory.Set<InboxMessage>().CountAsync(cancellationToken)}");
    Console.WriteLine($"Reservations: {await inventory.Reservations.CountAsync(cancellationToken)}");
    var lamp = await inventory.Lamps.SingleAsync(cancellationToken);
    Console.WriteLine($"Lamps available: {lamp.Available}");
    return;
}

var order = new Order(Guid.NewGuid());
orders.Orders.Add(order);

if (mode is "checkout-without-outbox")
{
    await orders.SaveChangesAsync(cancellationToken);
    Console.WriteLine($"Order {order.Id} saved. Checkout stopped before sending ReserveStock.");
    Environment.Exit(42);
    return;
}

// Start the transport with the outbox worker stopped so the pending command can be inspected.
var runtime = (MessagingRuntime)host.Services.GetRequiredService<IMessagingRuntime>();
await runtime.StartAsync(cancellationToken);

var bus = services.GetRequiredService<IMessageBus>();
var command = new ReserveStock(order.Id, order.Id, 1);

if (mode is "checkout-explicit")
{
    await using var transaction = await orders.Database.BeginTransactionAsync(cancellationToken);
    await bus.SendAsync(command, cancellationToken);
    await orders.SaveChangesAsync(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
}
else
{
    await orders.Outbox(bus).SendAsync(command, cancellationToken);
    await orders.SaveChangesAsync(cancellationToken);
}

Console.WriteLine($"Order {order.Id} and ReserveStock committed. Checkout stopped.");
Environment.Exit(42);

public sealed record ReserveStock(Guid OrderId, Guid ReservationId, int Quantity);
public sealed record Order(Guid Id);
public sealed record Reservation(Guid Id, Guid OrderId, Guid ReservationId);

public sealed class LampStock
{
    public int Id { get; set; }
    public int Available { get; set; }
}

public sealed class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.AddPostgresOutbox();
}

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<LampStock> Lamps => Set<LampStock>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.AddPostgresInbox();
}

public sealed class ReserveStockHandler(InventoryDbContext db) : IEventRequestHandler<ReserveStock>
{
    public async ValueTask HandleAsync(ReserveStock command, CancellationToken cancellationToken)
    {
        var stock = await db.Lamps.SingleAsync(cancellationToken);
        stock.Available -= command.Quantity;
        db.Reservations.Add(new Reservation(Guid.NewGuid(), command.OrderId, command.ReservationId));
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class ExitAfterCommit : DbTransactionInterceptor
{
    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine("Inventory stopped after commit, before acknowledging the command.");
        Environment.Exit(42);
        return Task.CompletedTask;
    }
}
