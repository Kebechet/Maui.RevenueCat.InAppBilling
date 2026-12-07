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
/// A cancelled call gives up its turn although its native operation keeps running, because RevenueCat cannot cancel one.
/// </para>
/// </remarks>
internal sealed class IdentityOperations(ILogger logger)
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    internal Task<TLoginResult> Login<TLoginResult>(
        Func<Task<TLoginResult>> logIn,
        CancellationToken cancellationToken)
    {
        return RunExclusively(logIn, cancellationToken);
    }

    /// <summary>
    /// Logs the identified user out. When the user is already anonymous, which both native SDKs refuse with
    /// LogOutAnonymousUserError, it returns the current customer info instead, or null when that cannot be read.
    /// </summary>
    internal Task<TCustomerInfo?> Logout<TCustomerInfo>(
        Func<bool> isAnonymous,
        Func<Task<TCustomerInfo>> getCurrentCustomerInfo,
        Func<Task<TCustomerInfo>> logOutIdentifiedUser,
        CancellationToken cancellationToken)
        where TCustomerInfo : class
    {
        return RunExclusively<TCustomerInfo?>(async () =>
        {
            if (!isAnonymous())
            {
                return await logOutIdentifiedUser();
            }

            logger.LogDebug("Logout skipped: the RevenueCat user is already anonymous.");

            try
            {
                return await getCurrentCustomerInfo();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "The customer info of the already anonymous user could not be read.");
                return null;
            }
        }, cancellationToken);
    }

    private async Task<TResult> RunExclusively<TResult>(
        Func<Task<TResult>> identityOperation,
        CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            return await identityOperation();
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
