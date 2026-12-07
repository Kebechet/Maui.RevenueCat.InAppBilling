using System.Collections.Concurrent;
using Maui.RevenueCat.InAppBilling.Enums;

namespace Maui.RevenueCat.InAppBilling.Services;

/// <summary>
/// Runs the operations of one <see cref="SequentialCategory"/> one at a time. Different categories do not wait for each
/// other.
/// </summary>
/// <remarks>
/// RevenueCat cannot cancel a call, so cancelling only ends the caller's wait and the operation keeps its turn. The
/// operation must therefore not use the caller's token: it would seem finished while RevenueCat still runs.
/// </remarks>
internal sealed class SequentialRunner(TimeSpan? maximumTurnDuration = null)
{
    /// <summary>
    /// How long an operation can hold up the next one. RevenueCat may not answer for minutes: on Android it answers a
    /// logout only once Google Play billing is connected.
    /// </summary>
    private static readonly TimeSpan _defaultMaximumTurnDuration = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _maximumTurnDuration = maximumTurnDuration ?? _defaultMaximumTurnDuration;
    private readonly ConcurrentDictionary<SequentialCategory, SemaphoreSlim> _semaphoresByCategory = new();

    internal async Task<TResult> Run<TResult>(
        SequentialCategory category,
        Func<Task<TResult>> operation,
        CancellationToken cancellationToken)
    {
        var semaphore = _semaphoresByCategory.GetOrAdd(category, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(cancellationToken);

        var operationTask = Start(operation);
        _ = EndTurn(operationTask, semaphore);

        return await operationTask.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Being async, it turns a synchronous throw into a failed task, so that also ends the turn.
    /// </summary>
    private static async Task<TResult> Start<TResult>(Func<Task<TResult>> operation)
    {
        return await operation();
    }

    private async Task EndTurn(Task operationTask, SemaphoreSlim semaphore)
    {
        await operationTask
            .WaitAsync(_maximumTurnDuration)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        semaphore.Release();

        // Nobody else awaits a cancelled operation, and error trackers report an unobserved failure as an error.
        await operationTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
