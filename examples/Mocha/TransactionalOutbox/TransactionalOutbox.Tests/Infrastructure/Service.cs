using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace TransactionalOutbox.Infrastructure;

/// <summary>
/// An order or inventory service that a test can call, crash or stop.
/// </summary>
public sealed class Service(IHost host) : IAsyncDisposable
{
    private bool _stopped;

    /// <summary>
    /// Runs the action with a service resolved from a new scope, like one request would,
    /// and fails after <see cref="Shop.Timeout"/>.
    /// </summary>
    public async Task ExecuteAsync<T>(Func<T, Task> action) where T : notnull
    {
        await using var scope = host.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<T>()).WaitAsync(Shop.Timeout);
    }

    /// <summary>
    /// Ends the service without a graceful shutdown. Handlers that are still running are
    /// cancelled, their open transactions roll back, and RabbitMQ requeues every message the
    /// service has not acknowledged.
    /// </summary>
    public async Task CrashAsync()
    {
        _stopped = true;
        await DisposeHostAsync();
    }

    /// <summary>
    /// Shuts the service down gracefully. Running handlers finish and acknowledge their
    /// messages first.
    /// </summary>
    public async Task StopAsync()
    {
        _stopped = true;
        using var timeout = new CancellationTokenSource(Shop.Timeout);
        await host.StopAsync(timeout.Token);
        await DisposeHostAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (!_stopped)
        {
            await StopAsync();
        }
    }

    private async Task DisposeHostAsync()
    {
        if (host is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync().AsTask().WaitAsync(Shop.Timeout);
        }
        else
        {
            host.Dispose();
        }
    }
}
