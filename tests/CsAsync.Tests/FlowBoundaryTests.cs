namespace CsAsync.Tests;

public class FlowBoundaryTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Timeout_IsTerminal_AndLateCallbackCannotAdvanceNextRun()
    {
        var flow = new Waterfall(new WaterfallOptions
        {
            TimeoutPerTask = TimeSpan.FromMilliseconds(250),
            MaxRetriesPerTask = 2
        });
        int attempts = 0, visits = 0, calls = 0;
        var started = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        flow.AddTask((Action<Exception> done) =>
        {
            Interlocked.Increment(ref attempts);
            started.TrySetResult(done);
        });
        flow.AddTask((Action<Exception> done) => { visits++; done(null!); });
        flow.Start(error =>
        {
            Interlocked.Increment(ref calls);
            finished.TrySetResult(error);
        });
        var late = await started.Task.WaitAsync(Limit);
        Assert.IsType<TimeoutException>(await finished.Task.WaitAsync(Limit));
        Assert.Equal(1, flow.RemainingCount);
        Assert.Equal(0, visits);
        late(null!);
        late(new Exception());
        await flow.RunAsync().WaitAsync(Limit);
        Assert.Equal(1, visits);
        Assert.Equal(1, attempts);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Retry_HasFreshCompletionGate_AndNoRecursion()
    {
        var flow = new Waterfall(new WaterfallOptions { MaxRetriesPerTask = 2_000 });
        int attempts = 0;
        Action<Exception>? stale = null;
        flow.AddTask((Action<Exception> done) =>
        {
            int current = ++attempts;
            stale?.Invoke(null!);
            stale = done;
            if (current == 1) throw new FormatException();
            done(current <= 2_000 ? new FormatException() : null!);
            done(new Exception());
        });
        await flow.RunAsync().WaitAsync(Limit);
        Assert.Equal(2_001, attempts);
    }

    [Fact]
    public async Task CancellationReportedByTask_IsNotRetried()
    {
        var flow = new Waterfall(new WaterfallOptions { MaxRetriesPerTask = 2 });
        int visits = 0;
        var ct = new CancellationToken(true);
        flow.AddTask((Action<Exception> done) => { visits++; done(new OperationCanceledException(ct)); });
        var run = flow.RunAsync();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Limit));
        Assert.True(run.IsCanceled);
        Assert.Equal(ct, error.CancellationToken);
        Assert.Equal(1, visits);
    }

    [Fact]
    public async Task OverlappingWaterfalls_AreRejected_WithoutStealingNextStep()
    {
        var flow = new Waterfall();
        var started = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        flow.AddTask((Action<Exception> done) => started.SetResult(done));
        flow.AddTask((Action<Exception> done) => done(null!));
        var run = flow.RunAsync();
        var finish = await started.Task.WaitAsync(Limit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => flow.RunAsync());
        Assert.Equal(1, flow.RemainingCount);
        finish(null!);
        await run.WaitAsync(Limit);
        Assert.Equal(0, flow.RemainingCount);
    }

    [Theory]
    [InlineData(-2, 0)]
    [InlineData(0, 1)]
    [InlineData(1, -1)]
    public async Task InvalidOptions_DoNotConsumeQueue(int timeoutMs, int retries)
    {
        var flow = new Waterfall(new WaterfallOptions
        {
            TimeoutPerTask = TimeSpan.FromMilliseconds(timeoutMs),
            MaxRetriesPerTask = retries
        });
        flow.AddTask((Action<Exception> done) => done(null!));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => flow.RunAsync());
        Assert.Equal(1, flow.RemainingCount);
    }

    [Fact]
    public async Task Each_DisposesEnumeratorOnPendingCancellation()
    {
        int disposals = 0;
        IEnumerable<int> Items()
        {
            try { yield return 1; yield return 2; }
            finally { disposals++; }
        }

        using var cts = new CancellationTokenSource();
        var pending = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = new Each<int>(Items(), (_, done) => pending.SetResult(done)).RunAsync(cts.Token);
        var late = await pending.Task.WaitAsync(Limit);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Limit));
        late(null!);
        Assert.Equal(1, disposals);
    }

    [Fact]
    public async Task SynchronousErrors_ReachCaller_IncludingPredicateAndEnumerator()
    {
        IEnumerable<int> Items()
        {
            yield return 1;
            throw new FormatException();
        }

        var each = new Each<int>(Items(), (_, done) => done(null!));
        await Assert.ThrowsAsync<FormatException>(() => each.RunAsync().WaitAsync(Limit));
        var loop = new Whilst(() => true, _ => throw new FormatException());
        await Assert.ThrowsAsync<FormatException>(() => loop.RunAsync().WaitAsync(Limit));
        var post = new DoWhilst(() => throw new FormatException(), done => done(null!));
        await Assert.ThrowsAsync<FormatException>(() => post.RunAsync().WaitAsync(Limit));
    }

    [Fact]
    public async Task DoWhilst_RunsOnceBeforeTesting_AndIgnoresDuplicateAndThrowAfterSuccess()
    {
        int visits = 0, checks = 0;
        var loop = new DoWhilst(() => { checks++; return false; }, done =>
        {
            visits++;
            done(null!);
            done(new Exception());
            throw new Exception();
        });
        await loop.RunAsync().WaitAsync(Limit);
        Assert.Equal(1, visits);
        Assert.Equal(1, checks);
    }

    [Fact]
    public async Task LegacyConstructors_StartOnce_AndReportCompletion()
    {
        int visits = 0;
        var each = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loop = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
#pragma warning disable CS0618
        _ = new Each([1, 2], (_, done) => { visits++; done(null!); }, error => each.SetResult(error));
        Assert.Null(await each.Task.WaitAsync(Limit));
        Assert.Equal(2, visits);
        _ = new Whilst(() => visits < 3, done => { visits++; done(null!); }, error => loop.SetResult(error));
#pragma warning restore CS0618
        Assert.Null(await loop.Task.WaitAsync(Limit));
        Assert.Equal(3, visits);
    }

    [Fact]
    public async Task ConcurrentCallbacks_AdvanceOnce_AndDeliverOneFinalSignal()
    {
        int visits = 0, calls = 0;
        var flow = new Waterfall();
        var started = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        flow.AddTask((Action<Exception> done) => started.SetResult(done));
        flow.AddTask((Action<Exception> done) => { Interlocked.Increment(ref visits); done(null!); });
        flow.Start(error =>
        {
            Interlocked.Increment(ref calls);
            finished.TrySetResult(error);
        });
        var signal = await started.Task.WaitAsync(Limit);
        await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => signal(null!)))).WaitAsync(Limit);
        Assert.Null(await finished.Task.WaitAsync(Limit));
        Assert.Equal(1, visits);
        Assert.Equal(1, calls);
    }
}
