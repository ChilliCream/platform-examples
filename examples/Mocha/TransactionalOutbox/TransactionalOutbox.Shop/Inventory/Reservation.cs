namespace TransactionalOutbox.Inventory;

/// <summary>
/// A reservation, keyed by the reservation ID from <see cref="ReserveStock"/>, so the
/// database rejects a second reservation for the same ID.
/// </summary>
public sealed record Reservation(Guid Id, Guid OrderId, int Quantity);
