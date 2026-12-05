namespace TransactionalOutbox.Infrastructure;

/// <summary>
/// What the order database, RabbitMQ and the inventory database hold at one point in a test.
/// </summary>
/// <param name="Orders">Orders in the order database.</param>
/// <param name="OutboxMessages">Commands in the order service's outbox, not yet sent.</param>
/// <param name="QueuedCommands">Commands waiting in the <c>stock-reservations</c> queue.</param>
/// <param name="DeadLetteredCommands">Commands that failed and moved to the error queue.</param>
/// <param name="InboxRecords">Messages the inventory inbox has recorded as processed.</param>
/// <param name="Reservations">Reservations in the inventory database.</param>
/// <param name="LampsAvailable">Lamps in stock.</param>
public sealed record ShopState(
    int Orders,
    int OutboxMessages,
    int QueuedCommands,
    int DeadLetteredCommands,
    int InboxRecords,
    int Reservations,
    int LampsAvailable)
{
    /// <summary>
    /// No orders, no messages anywhere, and ten lamps in stock.
    /// </summary>
    public static ShopState Initial { get; } = new(
        Orders: 0,
        OutboxMessages: 0,
        QueuedCommands: 0,
        DeadLetteredCommands: 0,
        InboxRecords: 0,
        Reservations: 0,
        LampsAvailable: 10);
}
