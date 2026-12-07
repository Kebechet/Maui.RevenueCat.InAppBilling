using Microsoft.Extensions.Logging;

namespace Maui.RevenueCat.InAppBilling.Services;

/// <summary>
/// Runs <see cref="IRevenueCatBilling.Login"/> and <see cref="IRevenueCatBilling.Logout"/> one at a time. Shared by the
/// Android and iOS implementations so it can be tested without a native SDK.
/// </summary>
/// <remarks>
/// The native SDKs let the two overlap, and each changes the user only after network calls. A logout that overlaps
/// another call therefore decides by a user who is about to change: a second logout gets refused, and a logout during a
/// login finds nothing to log out.
/// <para>
/// RevenueCat cannot cancel a call, so cancelling only ends the caller's wait and the call keeps its turn. The delegates
/// passed in here must therefore not use the caller's token: they would seem finished while RevenueCat still runs.
/// </para>
/// </remarks>
internal sealed class IdentityOperations(ILogger logger, TimeSpan? maximumTurnDuration = null)
{
    /// <summary>
    /// How long a call can hold up the next one. RevenueCat may not answer for minutes: on Android it answers a logout
    /// only once Google Play billing is connected.
    /// </summary>
    private static readonly TimeSpan _defaultMaximumTurnDuration = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _maximumTurnDuration = maximumTurnDuration ?? _defaultMaximumTurnDuration;
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    internal Task<TLoginResult> Login<TLoginResult>(
        Func<Task<TLoginResult>> logIn,
        CancellationToken cancellationToken)
    {
        return RunExclusively(logIn, cancellationToken);
    }

    /// <summary>
    /// Logs the identified user out. When the user is already anonymous, which both native SDKs refuse with
    /// LogOutAnonymousUserError, it returns the cached customer info instead, or null when nothing is cached.
    /// </summary>
    internal Task<TCustomerInfo?> Logout<TCustomerInfo>(
        Func<bool> isAnonymous,
        Func<Task<TCustomerInfo>> getCachedCustomerInfo,
        Func<Task<TCustomerInfo>> logOutIdentifiedUser,
        Func<Exception, bool> isAnonymousUserError,
        CancellationToken cancellationToken)
        where TCustomerInfo : class
    {
        return RunExclusively<TCustomerInfo?>(async () =>
        {
            if (!isAnonymous())
            {
                try
                {
                    return await logOutIdentifiedUser();
                }
                catch (Exception ex) when (isAnonymousUserError(ex))
                {
                    // The user became anonymous after the check, which is what the caller wanted.
                }
            }

            logger.LogDebug("Logout skipped: the RevenueCat user is already anonymous.");

            try
            {
                return await getCachedCustomerInfo();
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "The customer info of the already anonymous user is not cached.");
                return null;
            }
        }, cancellationToken);
    }

    private async Task<TResult> RunExclusively<TResult>(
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
