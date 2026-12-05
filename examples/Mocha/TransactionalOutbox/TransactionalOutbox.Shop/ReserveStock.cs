namespace TransactionalOutbox;

/// <summary>
/// Asks inventory to reserve stock for an order.
/// </summary>
public sealed record ReserveStock(Guid OrderId, Guid ReservationId, int Quantity);
