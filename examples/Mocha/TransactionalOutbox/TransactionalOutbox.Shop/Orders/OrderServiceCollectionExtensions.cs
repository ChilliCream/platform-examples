using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mocha;
using Mocha.EntityFrameworkCore;
using Mocha.Outbox;
using Mocha.Transport.RabbitMQ;

namespace TransactionalOutbox.Orders;

public static class OrderServiceCollectionExtensions
{
    /// <summary>
    /// Adds the order service: its database, checkout, and a message bus that sends
    /// <see cref="ReserveStock"/> through the Postgres outbox. RabbitMQ is reached through
    /// the <c>IConnectionFactory</c> registered by the caller.
    /// </summary>
    public static IServiceCollection AddOrderService(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<OrderDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<Checkout>();

        services
            .AddMessageBus()
            .Host(h => h.ServiceName("orders"))
            .AddMessage<ReserveStock>(m => m.Send(r => r.ToQueue("stock-reservations")))
            .AddEntityFramework<OrderDbContext>(p => p.UsePostgresOutbox())
            .AddRabbitMQ();

        return services;
    }
}
