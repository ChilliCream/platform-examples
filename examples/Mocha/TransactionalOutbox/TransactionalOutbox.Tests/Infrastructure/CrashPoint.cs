using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TransactionalOutbox.Inventory;

namespace TransactionalOutbox.Infrastructure;

/// <summary>
/// Holds the inventory transaction that saves a reservation at one point, until the test
/// crashes the service. <see cref="Reached"/> completes when the transaction gets there.
/// </summary>
public sealed class CrashPoint : DbTransactionInterceptor
{
    private readonly bool _afterCommit;
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private CrashPoint(bool afterCommit) => _afterCommit = afterCommit;

    /// <summary>
    /// The reservation, the stock update and the inbox record are saved but not committed.
    /// </summary>
    public static CrashPoint BeforeCommit() => new(afterCommit: false);

    /// <summary>
    /// The transaction has committed, and RabbitMQ has not received the acknowledgement.
    /// </summary>
    public static CrashPoint AfterCommit() => new(afterCommit: true);

    public Task Reached => _reached.Task.WaitAsync(Shop.Timeout);

    public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        if (!_afterCommit && SavesReservation(eventData))
        {
            await HoldAsync(cancellationToken);
        }

        return result;
    }

    public override async Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (_afterCommit && SavesReservation(eventData))
        {
            await HoldAsync(cancellationToken);
        }
    }

    private async Task HoldAsync(CancellationToken cancellationToken)
    {
        _reached.TrySetResult();

        // The crash cancels the handler, and with it this wait.
        await Task.Delay(System.Threading.Timeout.Infinite, cancellationToken);
    }

    private static bool SavesReservation(TransactionEventData eventData)
        => eventData.Context?.ChangeTracker.Entries<Reservation>().Any() is true;
}
