using TransactionalOutbox.Orders;

namespace TransactionalOutbox.Infrastructure;

/// <summary>
/// The two ways <see cref="Checkout"/> stores the order and the command together.
/// </summary>
public enum CheckoutPattern
{
    UnitOfWork,
    ExplicitTransaction
}

public static class CheckoutPatternExtensions
{
    public static Task PlaceOrderAsync(this Checkout checkout, CheckoutPattern pattern)
        => pattern switch
        {
            CheckoutPattern.UnitOfWork => checkout.PlaceOrderAsync(TestContext.Current.CancellationToken),
            CheckoutPattern.ExplicitTransaction => checkout.PlaceOrderInTransactionAsync(TestContext.Current.CancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern))
        };
}
