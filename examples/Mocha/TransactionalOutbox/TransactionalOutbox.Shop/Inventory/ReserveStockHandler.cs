using Microsoft.EntityFrameworkCore;
using Mocha;

namespace TransactionalOutbox.Inventory;

/// <summary>
/// Reserves lamps and lowers the available stock. Runs inside the transaction that
/// also holds the inbox record for the message.
/// </summary>
public sealed class ReserveStockHandler(InventoryDbContext db) : IEventRequestHandler<ReserveStock>
{
    public async ValueTask HandleAsync(ReserveStock command, CancellationToken cancellationToken)
    {
        var lamps = await db.Lamps.SingleAsync(cancellationToken);
        lamps.Available -= command.Quantity;

        db.Reservations.Add(new Reservation(command.ReservationId, command.OrderId, command.Quantity));

        await db.SaveChangesAsync(cancellationToken);
    }
}
