using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Mocha.Inbox;
using Mocha.Outbox;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using TransactionalOutbox.Inventory;
using TransactionalOutbox.Orders;

namespace TransactionalOutbox.Infrastructure;

/// <summary>
/// The order and inventory services of one test, with their own databases and RabbitMQ
/// virtual host.
/// </summary>
public sealed class Shop(
    string ordersConnectionString,
    string inventoryConnectionString,
    IConnectionFactory rabbitMQ)
{
    private const string Queue = "stock-reservations";
    private const string ErrorQueue = "stock-reservations_error";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public Task<Service> StartOrderServiceAsync()
        => StartAsync(services => services.AddOrderService(ordersConnectionString));

    /// <summary>
    /// Builds the order service without starting it, so its outbox worker never runs. A
    /// checkout in it is the last thing the service does before it crashes.
    /// </summary>
    public Service CreateOrderServiceWithoutOutboxWorker()
        => new(Build(services => services.AddOrderService(ordersConnectionString)));

    public Task<Service> StartInventoryServiceAsync(params IInterceptor[] interceptors)
        => StartAsync(services =>
        {
            services.AddInventoryService(inventoryConnectionString);
            services.ConfigureDbContext<InventoryDbContext>(options => options.AddInterceptors(interceptors));
        });

    public async Task<ShopState> ReadStateAsync()
    {
        await using var orders = CreateOrderDbContext();
        await using var inventory = CreateInventoryDbContext();
        await using var connection = await rabbitMQ.CreateConnectionAsync();

        return new ShopState(
            Orders: await orders.Orders.CountAsync(),
            OutboxMessages: await orders.Set<OutboxMessage>().CountAsync(),
            QueuedCommands: await CountMessagesAsync(connection, Queue),
            DeadLetteredCommands: await CountMessagesAsync(connection, ErrorQueue),
            InboxRecords: await inventory.Set<InboxMessage>().CountAsync(),
            Reservations: await inventory.Reservations.CountAsync(),
            LampsAvailable: (await inventory.Lamps.SingleAsync()).Available);
    }

    /// <summary>
    /// Reads the state until it matches the condition, and fails after <see cref="Timeout"/>.
    /// </summary>
    public async Task<ShopState> WaitForAsync(Func<ShopState, bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var state = await ReadStateAsync();
            if (condition(state))
            {
                return state;
            }

            if (waited.Elapsed > Timeout)
            {
                throw new TimeoutException($"The shop did not reach the expected state. It is at {state}.");
            }

            await Task.Delay(100);
        }
    }

    internal async Task CreateDatabasesAsync()
    {
        await using var orders = CreateOrderDbContext();
        await orders.Database.EnsureCreatedAsync();

        await using var inventory = CreateInventoryDbContext();
        await inventory.Database.EnsureCreatedAsync();
        inventory.Lamps.Add(new LampStock { Id = 1, Available = 10 });
        await inventory.SaveChangesAsync();
    }

    private async Task<Service> StartAsync(Action<IServiceCollection> configure)
    {
        var host = Build(configure);
        using var timeout = new CancellationTokenSource(Timeout);
        await host.StartAsync(timeout.Token);
        return new Service(host);
    }

    private IHost Build(Action<IServiceCollection> configure)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddSingleton(rabbitMQ);
        configure(builder.Services);
        return builder.Build();
    }

    private OrderDbContext CreateOrderDbContext()
        => new(new DbContextOptionsBuilder<OrderDbContext>().UseNpgsql(ordersConnectionString).Options);

    private InventoryDbContext CreateInventoryDbContext()
        => new(new DbContextOptionsBuilder<InventoryDbContext>().UseNpgsql(inventoryConnectionString).Options);

    private static async Task<int> CountMessagesAsync(IConnection connection, string queue)
    {
        await using var channel = await connection.CreateChannelAsync();
        try
        {
            return (int)await channel.MessageCountAsync(queue);
        }
        catch (OperationInterruptedException ex) when (ex.ShutdownReason?.ReplyCode == 404)
        {
            // Nobody has declared the queue yet.
            return 0;
        }
    }
}
