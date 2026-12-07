namespace Maui.RevenueCat.InAppBilling.Services;

/// <summary>
/// Runs <see cref="IRevenueCatBilling.Login"/> and <see cref="IRevenueCatBilling.Logout"/> one at a time. A class of its
/// own because <see cref="RevenueCatBilling"/> allows one instance per process, which all tests would have to share.
/// </summary>
/// <remarks>
/// The native SDKs let the two overlap, and each changes the user only after network calls. A logout that overlaps
/// another call therefore decides by a user who is about to change: a second logout gets refused, and a logout during a
/// login finds nothing to log out.
/// <para>
/// RevenueCat cannot cancel a call, so cancelling only ends the caller's wait and the call keeps its turn. The operation
/// passed in here must therefore not use the caller's token: it would seem finished while RevenueCat still runs.
/// </para>
/// </remarks>
internal sealed class IdentityOperations(TimeSpan? maximumTurnDuration = null)
{
    /// <summary>
    /// How long a call can hold up the next one. RevenueCat may not answer for minutes: on Android it answers a logout
    /// only once Google Play billing is connected.
    /// </summary>
    private static readonly TimeSpan _defaultMaximumTurnDuration = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _maximumTurnDuration = maximumTurnDuration ?? _defaultMaximumTurnDuration;
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    internal async Task<TResult> Run<TResult>(
        Func<Task<TResult>> identityOperation,
        CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);

        var identityOperationTask = Start(identityOperation);
        _ = EndTurn(identityOperationTask);

        return await identityOperationTask.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Being async, it turns a synchronous throw into a failed task, so that also ends the turn.
    /// </summary>
    private static async Task<TResult> Start<TResult>(Func<Task<TResult>> identityOperation)
    {
        return await identityOperation();
    }

    private async Task EndTurn(Task identityOperationTask)
    {
        await identityOperationTask
            .WaitAsync(_maximumTurnDuration)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _semaphore.Release();

        // Nobody else awaits a cancelled operation, and error trackers report an unobserved failure as an error.
        await identityOperationTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
