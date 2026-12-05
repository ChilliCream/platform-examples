using TransactionalOutbox.Infrastructure;
using TransactionalOutbox.Orders;

namespace TransactionalOutbox;

/// <summary>
/// Checkout saves an order and stores <see cref="ReserveStock"/> in the outbox, with both
/// checkout patterns.
/// </summary>
public sealed class CheckoutTests(Containers containers)
{
    [Theory]
    [InlineData(CheckoutPattern.UnitOfWork)]
    [InlineData(CheckoutPattern.ExplicitTransaction)]
    public async Task PlaceOrder_Should_ReserveOneLamp_When_NothingFails(CheckoutPattern pattern)
    {
        // arrange
        var shop = await containers.CreateShopAsync();
        await using var orders = await shop.StartOrderServiceAsync();
        await using var inventory = await shop.StartInventoryServiceAsync();

        // act
        await orders.ExecuteAsync<Checkout>(c => c.PlaceOrderAsync(pattern));
        var state = await shop.WaitForAsync(s => s.Reservations == 1 && s.OutboxMessages == 0);

        // assert
        Assert.Equal(
            ShopState.Initial with { Orders = 1, InboxRecords = 1, Reservations = 1, LampsAvailable = 9 },
            state);
    }

    [Theory]
    [InlineData(CheckoutPattern.UnitOfWork)]
    [InlineData(CheckoutPattern.ExplicitTransaction)]
    public async Task PlaceOrder_Should_KeepCommandInOutbox_When_OrderServiceCrashesAfterCommit(
        CheckoutPattern pattern)
    {
        // arrange
        var shop = await containers.CreateShopAsync();
        await using var orders = shop.CreateOrderServiceWithoutOutboxWorker();

        // act
        await orders.ExecuteAsync<Checkout>(c => c.PlaceOrderAsync(pattern));
        await orders.CrashAsync();
        var state = await shop.ReadStateAsync();

        // assert
        Assert.Equal(ShopState.Initial with { Orders = 1, OutboxMessages = 1 }, state);
    }

    [Theory]
    [InlineData(CheckoutPattern.UnitOfWork)]
    [InlineData(CheckoutPattern.ExplicitTransaction)]
    public async Task OutboxWorker_Should_SendCommand_When_OrderServiceRestartsAfterCrash(
        CheckoutPattern pattern)
    {
        // arrange
        var shop = await containers.CreateShopAsync();
        await using var crashed = shop.CreateOrderServiceWithoutOutboxWorker();
        await crashed.ExecuteAsync<Checkout>(c => c.PlaceOrderAsync(pattern));
        await crashed.CrashAsync();

        // act
        await using var orders = await shop.StartOrderServiceAsync();
        var state = await shop.WaitForAsync(s => s.OutboxMessages == 0);

        // assert
        Assert.Equal(ShopState.Initial with { Orders = 1, QueuedCommands = 1 }, state);
    }
}
