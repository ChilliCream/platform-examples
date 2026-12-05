using Microsoft.EntityFrameworkCore;
using Mocha;
using Mocha.EntityFrameworkCore;

namespace TransactionalOutbox.Orders;

/// <summary>
/// Places an order for one lamp and stores <see cref="ReserveStock"/> in the outbox
/// in the same transaction as the order.
/// </summary>
public sealed class Checkout(OrderDbContext db, IMessageBus bus)
{
    /// <summary>
    /// Stages the command on the context, so <c>SaveChangesAsync</c> saves the order
    /// and the command in one transaction.
    /// </summary>
    public async Task<Order> PlaceOrderAsync(CancellationToken cancellationToken)
    {
        var order = new Order(Guid.NewGuid());

        db.Orders.Add(order);
        await db.Outbox(bus).SendAsync(ReserveOneLamp(order), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return order;
    }

    /// <summary>
    /// Sends the command while an explicit transaction is open, so committing the
    /// transaction saves the order and the command.
    /// </summary>
    public async Task<Order> PlaceOrderInTransactionAsync(CancellationToken cancellationToken)
    {
        var order = new Order(Guid.NewGuid());

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        db.Orders.Add(order);
        await bus.SendAsync(ReserveOneLamp(order), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return order;
    }

    private static ReserveStock ReserveOneLamp(Order order)
        => new(order.Id, ReservationId: Guid.NewGuid(), Quantity: 1);
}
