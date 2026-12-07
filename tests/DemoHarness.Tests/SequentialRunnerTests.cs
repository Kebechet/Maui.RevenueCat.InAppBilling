using System.Runtime.CompilerServices;
using Maui.RevenueCat.InAppBilling.Enums;
using Maui.RevenueCat.InAppBilling.Services;
using Xunit;

namespace DemoHarness.Tests;

public class SequentialRunnerTests
{
    private const SequentialCategory Category = SequentialCategory.Auth;
    private const SequentialCategory OtherCategory = SequentialCategory.Auth + 1;
    private const string FirstResult = "first result";
    private const string NextResult = "next result";

    /// <summary>
    /// A call that is never given its turn waits forever, so without a timeout it would hang the run instead of failing.
    /// </summary>
    private const int TimeoutMilliseconds = 10_000;

    private readonly TaskCompletionSource<string> _firstRequest = new();
    private SequentialRunner _sequentialRunner = new();
    private bool _hasNextStarted;

    private Task<string> RunFirst(CancellationToken cancellationToken = default)
    {
        return _sequentialRunner.Run(Category, () => _firstRequest.Task, cancellationToken);
    }

    private Task<string> RunNext(
        SequentialCategory category = Category,
        CancellationToken cancellationToken = default)
    {
        return _sequentialRunner.Run(category, () =>
        {
            _hasNextStarted = true;
            return Task.FromResult(NextResult);
        }, cancellationToken);
    }

    private async Task RunFirstAndCancelIt()
    {
        using var cancellationTokenSource = new CancellationTokenSource();

        var first = RunFirst(cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
    }

    /// <summary>
    /// Sentry SATISFIT-APP-78 in the SatisFIT app: the user tapped Logout again while the first logout was running.
    /// </summary>
    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_WhileAnotherRuns_StartsAfterItFinishes()
    {
        var first = RunFirst();
        var next = RunNext();
        Assert.False(_hasNextStarted);

        _firstRequest.SetResult(FirstResult);

        Assert.Equal(FirstResult, await first);
        Assert.Equal(NextResult, await next);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_WhileAnotherCategoryRuns_DoesNotWait()
    {
        _ = RunFirst();

        Assert.Equal(NextResult, await RunNext(OtherCategory));
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_AfterAnotherFails_StillRuns()
    {
        _firstRequest.SetException(new HttpRequestException());

        await Assert.ThrowsAsync<HttpRequestException>(() => RunFirst());

        Assert.Equal(NextResult, await RunNext());
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_AfterAnotherThrowsSynchronously_StillRuns()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            _sequentialRunner.Run<string>(Category, () => throw new HttpRequestException(), CancellationToken.None));

        Assert.Equal(NextResult, await RunNext());
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_CancelledWhileWaiting_NeverStarts()
    {
        using var cancellationTokenSource = new CancellationTokenSource();

        var first = RunFirst();
        var cancelled = RunNext(cancellationToken: cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        _firstRequest.SetResult(FirstResult);
        await first;

        Assert.False(_hasNextStarted);
        Assert.Equal(NextResult, await RunNext());
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_AfterRunningOneIsCancelled_StartsAfterItFinishes()
    {
        await RunFirstAndCancelIt();

        var next = RunNext();
        Assert.False(_hasNextStarted);

        _firstRequest.SetResult(FirstResult);

        Assert.Equal(NextResult, await next);
    }

    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_AfterOneThatNeverFinishes_StillRuns()
    {
        _sequentialRunner = new SequentialRunner(maximumTurnDuration: TimeSpan.FromMilliseconds(50));

        _ = RunFirst();

        Assert.Equal(NextResult, await RunNext());
    }

    /// <summary>
    /// Error trackers report an unobserved task exception as an error, and nobody awaits a cancelled operation any more.
    /// </summary>
    [Fact(Timeout = TimeoutMilliseconds)]
    public async Task Run_CancelledAndFailsAfterItsTurn_LeavesNoUnobservedException()
    {
        var isUnobserved = false;
        void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            isUnobserved |= args.Exception.InnerException is LateException;
        }

        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        try
        {
            await CancelThenFailAfterTheTurn();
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
    /// Kept apart and not inlined, with a request of its own, so that nothing in the test keeps the failed task alive.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task CancelThenFailAfterTheTurn()
    {
        var sequentialRunner = new SequentialRunner(maximumTurnDuration: TimeSpan.FromMilliseconds(50));
        var request = new TaskCompletionSource<string>();
        using var cancellationTokenSource = new CancellationTokenSource();

        var cancelled = sequentialRunner.Run(Category, () => request.Task, cancellationTokenSource.Token);
        await cancellationTokenSource.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        await sequentialRunner.Run(Category, () => Task.FromResult(NextResult), CancellationToken.None);
        request.SetException(new LateException());
    }

    private sealed class LateException : Exception;
}
