namespace CsAsync.Tests;

public class CancellationTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("Waterfall")]
    [InlineData("Each")]
    [InlineData("Whilst")]
    [InlineData("DoWhilst")]
    [InlineData("Parallel")]
    public async Task PendingCallback_CanBeCancelled_AndLateSignalsAreIgnored(string flow)
    {
        using var cts = new CancellationTokenSource();
        var started = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        int attempts = 0, calls = 0;
        void Pending(Action<Exception> done)
        {
            Interlocked.Increment(ref attempts);
            started.TrySetResult(done);
        }

        var waterfall = new Waterfall(new WaterfallOptions { MaxRetriesPerTask = 2 });
        waterfall.AddTask(Pending);
        var parallel = new Parallel();
        parallel.AddTask(Pending);
        Action<Action<Exception>, CancellationToken> start = flow switch
        {
            "Waterfall" => waterfall.Start,
            "Each" => new Each<int>([1, 2], (_, cb) => Pending(cb)).Start,
            "Whilst" => new Whilst(() => true, Pending).Start,
            "DoWhilst" => new DoWhilst(() => true, Pending).Start,
            "Parallel" => parallel.Start,
            _ => throw new ArgumentException(flow)
        };

        var finished = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        start(error =>
        {
            Interlocked.Increment(ref calls);
            finished.TrySetResult(error);
        }, cts.Token);
        var late = await started.Task.WaitAsync(Limit);
        cts.Cancel();
        var cancellation = Assert.IsType<OperationCanceledException>(await finished.Task.WaitAsync(Limit));
        Assert.Equal(cts.Token, cancellation.CancellationToken);
        late(null!);
        late(new Exception());
        Assert.Equal(1, calls);
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task PreCancelled_DoesNotEvaluateConditionOrConsumeTasks()
    {
        var ct = new CancellationToken(true);
        var flow = new Waterfall();
        flow.AddTask((Action<Exception> _) => throw new Exception());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => flow.RunAsync(ct));
        Assert.Equal(1, flow.RemainingCount);
        var loop = new Whilst(() => throw new Exception(), _ => throw new Exception());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loop.RunAsync(ct));
        var post = new DoWhilst(() => throw new Exception(), _ => throw new Exception());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => post.RunAsync(ct));
    }

    [Fact]
    public async Task Collect_CancellationDoesNotPublishOrLeakIntoNextRun()
    {
        using var cts = new CancellationTokenSource();
        var batch = new Parallel();
        var pending = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        batch.AddTask(done =>
        {
            if (!pending.TrySetResult(done)) done(null!);
        });
        int conversions = 0;
        var first = batch.RunAndCollectAsync<int>(publish => _ => publish(++conversions), cts.Token);
        var late = await pending.Task.WaitAsync(Limit);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(Limit));
        late(null!);
        var results = await batch.RunAndCollectAsync<int>(publish => _ => publish(++conversions)).WaitAsync(Limit);
        Assert.Equal(1, Assert.Single(results));
        Assert.Equal(1, conversions);
    }
}
