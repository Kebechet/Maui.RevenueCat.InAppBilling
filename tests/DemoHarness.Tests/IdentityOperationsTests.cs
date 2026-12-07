using Maui.RevenueCat.InAppBilling.Services;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace DemoHarness.Tests;

public class IdentityOperationsTests
{
    private const string CurrentCustomerInfo = "current customer info";
    private const string LoggedOutCustomerInfo = "logged out customer info";

    private readonly ILogger _logger = Substitute.For<ILogger>();
    private readonly IdentityOperations _identityOperations;

    private bool _isAnonymous;
    private int _logOutCallCount;

    public IdentityOperationsTests()
    {
        _identityOperations = new IdentityOperations(_logger);
    }

    private Task<string?> Logout(
        Func<Task<string>>? getCurrentCustomerInfo = null,
        Func<Task<string>>? logOutIdentifiedUser = null,
        CancellationToken cancellationToken = default)
    {
        return _identityOperations.Logout(
            () => _isAnonymous,
            getCurrentCustomerInfo ?? (() => Task.FromResult(CurrentCustomerInfo)),
            logOutIdentifiedUser ?? (() => NativeLogOut(Task.CompletedTask)),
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
            throw new InvalidOperationException("LogOutAnonymousUserError");
        }

        _isAnonymous = true;
        return LoggedOutCustomerInfo;
    }

    private void AssertNothingLoggedAboveDebug()
    {
        Assert.DoesNotContain(_logger.ReceivedCalls(), x =>
            x.GetMethodInfo().Name == nameof(ILogger.Log) &&
            (LogLevel)x.GetArguments()[0]! > LogLevel.Debug);
    }

    [Fact]
    public async Task Logout_IdentifiedUser_LogsOut()
    {
        var customerInfo = await Logout();

        Assert.Equal(1, _logOutCallCount);
        Assert.Equal(LoggedOutCustomerInfo, customerInfo);
    }

    [Fact]
    public async Task Logout_IdentifiedUserLogoutFails_Throws()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Logout(logOutIdentifiedUser: () => throw new HttpRequestException()));
    }

    [Fact]
    public async Task Logout_AnonymousUser_ReturnsCurrentCustomerInfoWithoutLoggingOut()
    {
        _isAnonymous = true;

        var customerInfo = await Logout();

        Assert.Equal(0, _logOutCallCount);
        Assert.Equal(CurrentCustomerInfo, customerInfo);
        AssertNothingLoggedAboveDebug();
    }

    [Fact]
    public async Task Logout_AnonymousUserCustomerInfoUnreadable_ReturnsNull()
    {
        _isAnonymous = true;

        var customerInfo = await Logout(getCurrentCustomerInfo: () => throw new HttpRequestException());

        Assert.Null(customerInfo);
        AssertNothingLoggedAboveDebug();
    }

    [Fact]
    public async Task Logout_AnonymousUserCustomerInfoReadCancelled_Throws()
    {
        _isAnonymous = true;

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Logout(getCurrentCustomerInfo: () => throw new OperationCanceledException()));
    }

    /// <summary>
    /// Sentry SATISFIT-APP-78 in the SatisFIT app: the user tapped Logout again while the first logout was running.
    /// </summary>
    [Fact]
    public async Task Logout_WhileAnotherLogoutRuns_LogsOutOnceAndBothSucceed()
    {
        var attributeSync = new TaskCompletionSource();

        var firstLogout = Logout(logOutIdentifiedUser: () => NativeLogOut(attributeSync.Task));
        var secondLogout = Logout(logOutIdentifiedUser: () => NativeLogOut(attributeSync.Task));
        attributeSync.SetResult();

        Assert.Equal(LoggedOutCustomerInfo, await firstLogout);
        Assert.Equal(CurrentCustomerInfo, await secondLogout);
        Assert.Equal(1, _logOutCallCount);
    }

    [Fact]
    public async Task Logout_WhileLoginRuns_LogsOutTheUserWhoLoggedIn()
    {
        _isAnonymous = true;
        var nativeLogin = new TaskCompletionSource();

        var login = _identityOperations.Login(async () =>
        {
            await nativeLogin.Task;
            _isAnonymous = false;
            return "logged in customer info";
        }, CancellationToken.None);
        var logout = Logout();
        nativeLogin.SetResult();
        await login;

        Assert.Equal(LoggedOutCustomerInfo, await logout);
        Assert.True(_isAnonymous);
    }

    [Fact]
    public async Task Logout_AfterLoginFails_StillRuns()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            _identityOperations.Login<string>(() => throw new HttpRequestException(), CancellationToken.None));

        Assert.Equal(LoggedOutCustomerInfo, await Logout());
    }

    [Fact]
    public async Task Logout_CancelledWhileWaitingForLogin_ThrowsWithoutLoggingOut()
    {
        var nativeLogin = new TaskCompletionSource<string>();
        using var cancellationTokenSource = new CancellationTokenSource();

        var login = _identityOperations.Login(() => nativeLogin.Task, CancellationToken.None);
        var logout = Logout(cancellationToken: cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => logout);
        Assert.Equal(0, _logOutCallCount);

        nativeLogin.SetResult("logged in customer info");
        await login;
        Assert.Equal(LoggedOutCustomerInfo, await Logout());
    }
}
