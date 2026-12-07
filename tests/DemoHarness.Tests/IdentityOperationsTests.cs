using System.Runtime.CompilerServices;
using Maui.RevenueCat.InAppBilling.Services;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace DemoHarness.Tests;

public class IdentityOperationsTests
{
    private const string CachedCustomerInfo = "cached customer info";
    private const string LoggedInCustomerInfo = "logged in customer info";
    private const string LoggedOutCustomerInfo = "logged out customer info";

    /// <summary>
    /// A call that is never given its turn waits forever, so without a timeout it would hang the run instead of failing.
    /// </summary>
    private const int TimeoutMilliseconds = 10_000;

    private readonly ILogger _logger = Substitute.For<ILogger>();
    private readonly IdentityOperations _identityOperations;

    private bool _isAnonymous;
    private int _logOutCallCount;

    public IdentityOperationsTests()
    {
        _identityOperations = new IdentityOperations(_logger);
    }

    private Task<string?> Logout(
        Func<Task<string>>? getCachedCustomerInfo = null,
        Func<Task<string>>? logOutIdentifiedUser = null,
        CancellationToken cancellationToken = default)
    {
        return _identityOperations.Logout(
            () => _isAnonymous,
            getCachedCustomerInfo ?? (() => Task.FromResult(CachedCustomerInfo)),
            logOutIdentifiedUser ?? (() => NativeLogOut(Task.CompletedTask)),
            x => x is AnonymousUserException,
            cancellationToken);
    }

    /// <summary>
    /// The order of purchases-ios: it waits for the subscriber attributes to sync, and only then refuses an anonymous
    /// user or switches to a new anonymous ID.
    /// </summary>
    private async Task<string> NativeLogOut(Task attributeSync)
    {
        _logOutCallCount++;
        await attributeSync;

        if (_isAnonymous)
        {
            throw new AnonymousUserException();
        }

        _isAnonymous = true;
        return LoggedOutCustomerInfo;
    }

    private async Task<string> NativeLogIn(Task request)
    {
        await request;

        _isAnonymous = false;
        return LoggedInCustomerInfo;
    }

    private void AssertNothingLoggedAboveDebug()
    {
        Assert.DoesNotContain(_logger.ReceivedCalls(), x =>
            x.GetMethodInfo().Name == nameof(ILogger.Log) &&
            (LogLevel)x.GetArguments()[0]! > LogLevel.Debug);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_IdentifiedUser_LogsOut()
    {
        var customerInfo = await Logout();

        Assert.Equal(1, _logOutCallCount);
        Assert.Equal(LoggedOutCustomerInfo, customerInfo);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_IdentifiedUserLogoutFails_Throws()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Logout(logOutIdentifiedUser: () => throw new HttpRequestException()));
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_AnonymousUser_ReturnsCachedCustomerInfoWithoutLoggingOut()
    {
        _isAnonymous = true;

        var customerInfo = await Logout();

        Assert.Equal(0, _logOutCallCount);
        Assert.Equal(CachedCustomerInfo, customerInfo);
        AssertNothingLoggedAboveDebug();
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_AnonymousUserNothingCached_ReturnsNull()
    {
        _isAnonymous = true;

        var customerInfo = await Logout(getCachedCustomerInfo: () => throw new InvalidOperationException());

        Assert.Null(customerInfo);
        AssertNothingLoggedAboveDebug();
    }

    /// <summary>
    /// Code that calls the native SDK directly can still switch the user after the anonymous check.
    /// </summary>
    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_RefusedBecauseUserIsAnonymous_ReturnsCachedCustomerInfo()
    {
        var customerInfo = await Logout(logOutIdentifiedUser: () => throw new AnonymousUserException());

        Assert.Equal(CachedCustomerInfo, customerInfo);
        AssertNothingLoggedAboveDebug();
    }

    /// <summary>
    /// Sentry SATISFIT-APP-78 in the SatisFIT app: the user tapped Logout again while the first logout was running.
    /// </summary>
    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_WhileAnotherLogoutRuns_LogsOutOnceAndBothSucceed()
    {
        var attributeSync = new TaskCompletionSource();

        var firstLogout = Logout(logOutIdentifiedUser: () => NativeLogOut(attributeSync.Task));
        var secondLogout = Logout(logOutIdentifiedUser: () => NativeLogOut(attributeSync.Task));
        attributeSync.SetResult();

        Assert.Equal(LoggedOutCustomerInfo, await firstLogout);
        Assert.Equal(CachedCustomerInfo, await secondLogout);
        Assert.Equal(1, _logOutCallCount);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_WhileLoginRuns_LogsOutTheUserWhoLoggedIn()
    {
        _isAnonymous = true;
        var loginRequest = new TaskCompletionSource();

        var login = _identityOperations.Login(() => NativeLogIn(loginRequest.Task), CancellationToken.None);
        var logout = Logout();
        loginRequest.SetResult();
        await login;

        Assert.Equal(LoggedOutCustomerInfo, await logout);
        Assert.True(_isAnonymous);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_AfterLoginFails_StillRuns()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            _identityOperations.Login<string>(() => throw new HttpRequestException(), CancellationToken.None));

        Assert.Equal(LoggedOutCustomerInfo, await Logout());
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_CancelledWhileWaitingForLogin_ThrowsWithoutLoggingOut()
    {
        var loginRequest = new TaskCompletionSource();
        using var cancellationTokenSource = new CancellationTokenSource();

        var login = _identityOperations.Login(() => NativeLogIn(loginRequest.Task), CancellationToken.None);
        var logout = Logout(cancellationToken: cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => logout);
        Assert.Equal(0, _logOutCallCount);

        loginRequest.SetResult();
        await login;
        Assert.Equal(LoggedOutCustomerInfo, await Logout());
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_AfterRunningLoginIsCancelled_LogsOutTheUserWhoLoggedIn()
    {
        _isAnonymous = true;
        var loginRequest = new TaskCompletionSource();
        using var cancellationTokenSource = new CancellationTokenSource();

        var login = _identityOperations.Login(() => NativeLogIn(loginRequest.Task), cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => login);

        var logout = Logout();
        loginRequest.SetResult();

        Assert.Equal(LoggedOutCustomerInfo, await logout);
        Assert.True(_isAnonymous);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Logout_AfterRunningLogoutIsCancelled_LogsOutOnce()
    {
        var attributeSync = new TaskCompletionSource();
        using var cancellationTokenSource = new CancellationTokenSource();

        var cancelledLogout = Logout(
            logOutIdentifiedUser: () => NativeLogOut(attributeSync.Task),
            cancellationToken: cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledLogout);

        var logout = Logout(logOutIdentifiedUser: () => NativeLogOut(attributeSync.Task));
        attributeSync.SetResult();

        Assert.Equal(CachedCustomerInfo, await logout);
        Assert.Equal(1, _logOutCallCount);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Login_AfterCallThatNeverFinishes_StillRuns()
    {
        var identityOperations = new IdentityOperations(_logger, maximumTurnDuration: TimeSpan.FromMilliseconds(50));
        var neverFinishedRequest = new TaskCompletionSource<string>();

        _ = identityOperations.Login(() => neverFinishedRequest.Task, CancellationToken.None);
        var customerInfo = await identityOperations.Login(() => NativeLogIn(Task.CompletedTask), CancellationToken.None);

        Assert.Equal(LoggedInCustomerInfo, customerInfo);
    }

    /// <summary>
    /// Error trackers report an unobserved task exception as an error, and nobody awaits a cancelled login any more.
    /// </summary>
    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Login_CancelledAndFailsAfterItsTurn_LeavesNoUnobservedException()
    {
        var isUnobserved = false;
        void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            isUnobserved |= args.Exception.InnerException is LateLoginException;
        }

        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        try
        {
            await CancelLoginThenFailItAfterItsTurn();
            await Task.Delay(100);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        }

        Assert.False(isUnobserved);
    }

    /// <summary>
    /// Kept apart and not inlined so that no local of the test keeps the failed task alive.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task CancelLoginThenFailItAfterItsTurn()
    {
        var identityOperations = new IdentityOperations(_logger, maximumTurnDuration: TimeSpan.FromMilliseconds(50));
        var loginRequest = new TaskCompletionSource();
        using var cancellationTokenSource = new CancellationTokenSource();

        var login = identityOperations.Login(() => NativeLogIn(loginRequest.Task), cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => login);

        await identityOperations.Login(() => NativeLogIn(Task.CompletedTask), CancellationToken.None);
        loginRequest.SetException(new LateLoginException());
    }

    private sealed class AnonymousUserException : Exception;

    private sealed class LateLoginException : Exception;
}
