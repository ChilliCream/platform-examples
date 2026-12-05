using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mocha;
using Mocha.EntityFrameworkCore;
using Mocha.Inbox;
using Mocha.Transport.RabbitMQ;

[assembly: MessagingModule("Inventory")]

namespace TransactionalOutbox.Inventory;

public static class InventoryServiceCollectionExtensions
{
    /// <summary>
    /// Adds the inventory service: its database and a message bus that handles
    /// <see cref="ReserveStock"/> from the <c>stock-reservations</c> queue, with one transaction
    /// and one inbox record per message. RabbitMQ is reached through the
    /// <c>IConnectionFactory</c> registered by the caller.
    /// </summary>
    public static IServiceCollection AddInventoryService(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<InventoryDbContext>(options => options.UseNpgsql(connectionString));

        services
            .AddMessageBus()
            .Host(h => h.ServiceName("inventory"))
            .AddInventory()
            .AddEntityFramework<InventoryDbContext>(p =>
            {
                p.UseTransaction();
                p.UsePostgresInbox();
            })
            .AddRabbitMQ(t => t.Endpoint("stock-reservations").Handler<ReserveStockHandler>());

        return services;
    }
}
