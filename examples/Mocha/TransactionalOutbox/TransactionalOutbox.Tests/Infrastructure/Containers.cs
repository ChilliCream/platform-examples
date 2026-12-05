using Npgsql;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

[assembly: AssemblyFixture(typeof(TransactionalOutbox.Infrastructure.Containers))]

namespace TransactionalOutbox.Infrastructure;

/// <summary>
/// One Postgres and one RabbitMQ container for the whole test run. Each test gets its
/// own databases and its own RabbitMQ virtual host from <see cref="CreateShopAsync"/>.
/// </summary>
public sealed class Containers : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.6").Build();

    private readonly RabbitMqContainer _rabbitMQ = new RabbitMqBuilder("rabbitmq:4.3").Build();

    public async ValueTask InitializeAsync()
        => await Task.WhenAll(_postgres.StartAsync(), _rabbitMQ.StartAsync());

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await _rabbitMQ.DisposeAsync();
    }

    /// <summary>
    /// Creates the order and inventory databases with ten lamps in stock, and an empty
    /// RabbitMQ virtual host.
    /// </summary>
    public async Task<Shop> CreateShopAsync()
    {
        var id = Guid.NewGuid().ToString("N");

        await RabbitMQCtlAsync("add_vhost", id);
        await RabbitMQCtlAsync("set_permissions", "-p", id, RabbitMqBuilder.DefaultUsername, ".*", ".*", ".*");

        var rabbitMQ = new ConnectionFactory
        {
            Uri = new Uri(_rabbitMQ.GetConnectionString()),
            VirtualHost = id
        };

        var shop = new Shop(
            ordersConnectionString: Database($"orders_{id}"),
            inventoryConnectionString: Database($"inventory_{id}"),
            rabbitMQ);
        await shop.CreateDatabasesAsync();

        return shop;
    }

    private string Database(string name)
        => new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = name }.ConnectionString;

    private async Task RabbitMQCtlAsync(params string[] arguments)
    {
        var result = await _rabbitMQ.ExecAsync(["rabbitmqctl", .. arguments]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"rabbitmqctl {arguments[0]} failed: {result.Stderr}");
        }
    }
}
