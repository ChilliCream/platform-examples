using TransactionalOutbox.Infrastructure;
using TransactionalOutbox.Orders;

namespace TransactionalOutbox;

/// <summary>
/// Inventory crashes while it handles <see cref="ReserveStock"/>, and RabbitMQ delivers the
/// command again once inventory is back.
/// </summary>
public sealed class InventoryTests(Containers containers)
{
    [Fact]
    public async Task ReserveStock_Should_SkipRedelivery_When_InventoryCrashesAfterCommit()
    {
        // arrange
        var shop = await containers.CreateShopAsync();
        await using var orders = await shop.StartOrderServiceAsync();
        var crash = CrashPoint.AfterCommit();
        await using var inventory = await shop.StartInventoryServiceAsync(crash);
        await orders.ExecuteAsync<Checkout>(c => c.PlaceOrderAsync(CheckoutPattern.UnitOfWork));
        await crash.Reached;
        await inventory.CrashAsync();
        var afterCrash = await shop.WaitForAsync(s => s.QueuedCommands == 1 && s.OutboxMessages == 0);

        // act
        await using var restarted = await shop.StartInventoryServiceAsync();
        await shop.WaitForAsync(s => s.QueuedCommands == 0);
        await restarted.StopAsync();
        var afterRestart = await shop.ReadStateAsync();

        // assert
        Assert.Equal(
            ShopState.Initial with
            {
                Orders = 1,
                QueuedCommands = 1,
                InboxRecords = 1,
                Reservations = 1,
                LampsAvailable = 9
            },
            afterCrash);
        Assert.Equal(
            ShopState.Initial with { Orders = 1, InboxRecords = 1, Reservations = 1, LampsAvailable = 9 },
            afterRestart);
    }

    [Fact]
    public async Task ReserveStock_Should_ReserveOnRedelivery_When_InventoryCrashesBeforeCommit()
    {
        // arrange
        var shop = await containers.CreateShopAsync();
        await using var orders = await shop.StartOrderServiceAsync();
        var crash = CrashPoint.BeforeCommit();
        await using var inventory = await shop.StartInventoryServiceAsync(crash);
        await orders.ExecuteAsync<Checkout>(c => c.PlaceOrderAsync(CheckoutPattern.UnitOfWork));
        await crash.Reached;
        await inventory.CrashAsync();
        var afterCrash = await shop.WaitForAsync(s => s.QueuedCommands == 1 && s.OutboxMessages == 0);

        // act
        await using var restarted = await shop.StartInventoryServiceAsync();
        await shop.WaitForAsync(s => s.QueuedCommands == 0);
        await restarted.StopAsync();
        var afterRestart = await shop.ReadStateAsync();

        // assert
        Assert.Equal(ShopState.Initial with { Orders = 1, QueuedCommands = 1 }, afterCrash);
        Assert.Equal(
            ShopState.Initial with { Orders = 1, InboxRecords = 1, Reservations = 1, LampsAvailable = 9 },
            afterRestart);
    }
}
