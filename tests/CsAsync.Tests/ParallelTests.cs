using System.Threading.Channels;

namespace CsAsync.Tests;

public class ParallelTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Start_ReturnsBeforeSlotsFree_AndEnforcesLimitUntilCallback()
    {
        using var cts = new CancellationTokenSource();
        var batch = new Parallel(new ParallelOptions { MaxConcurrency = 2 });
        var ready = Channel.CreateUnbounded<Action<Exception>>();
        var finished = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0, exceeded = 0, calls = 0;
        for (int i = 0; i < 12; i++)
        {
            batch.AddTask(done =>
            {
                if (Interlocked.Increment(ref active) > 2)
                    Interlocked.Increment(ref exceeded);
                ready.Writer.TryWrite(done);
            });
        }

        // Guard the test itself against a synchronous wait inside Start.
        var start = Task.Run(() => batch.Start(error =>
        {
            Interlocked.Increment(ref calls);
            finished.TrySetResult(error);
        }, cts.Token));
        try
        {
            await start.WaitAsync(Limit);
            for (int i = 0; i < 12; i++)
            {
                var done = await ready.Reader.ReadAsync().AsTask().WaitAsync(Limit);
                if (i == 0)
                    await ready.Reader.WaitToReadAsync().AsTask().WaitAsync(Limit);
                Interlocked.Decrement(ref active);
                done(null!);
                done(new Exception("duplicate"));
            }
            Assert.Null(await finished.Task.WaitAsync(Limit));
            Assert.Equal(0, exceeded);
            Assert.Equal(1, calls);
        }
        finally
        {
            cts.Cancel();
        }
    }

    [Fact]
    public async Task Collect_UsesOneAdapterPerSlot_InRegistrationOrder_WithoutMutatingTasks()
    {
        var batch = new Parallel();
        var first = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        int runs = 0, factories = 0, conversions = 0;
        batch.AddTask(done =>
        {
            if (Interlocked.Increment(ref runs) == 1) first.SetResult(done);
            else done(null!);
        });
        batch.AddTask(done =>
        {
            if (!second.TrySetResult(done)) done(null!);
        });

        var run = batch.RunAndCollectAsync<int>(publish =>
        {
            int slot = ++factories;
            return error =>
            {
                Interlocked.Increment(ref conversions);
                publish(slot);
                publish(-1);
            };
        });
        (await second.Task.WaitAsync(Limit))(null!);
        Assert.False(run.IsCompleted);
        var complete = await first.Task.WaitAsync(Limit);
        complete(null!);
        complete(new Exception());
        Assert.Equal(new[] { 1, 2 }, await run.WaitAsync(Limit));
        await batch.RunAsync().WaitAsync(Limit);
        Assert.Equal(2, runs);
        Assert.Equal(2, conversions);
        Assert.Equal(2, factories);
    }

    [Fact]
    public async Task Failure_DoesNotWaitForHungPeer_OrRunQueuedTask()
    {
        var batch = new Parallel(new ParallelOptions { MaxConcurrency = 2 });
        var ready = Channel.CreateUnbounded<Action<Exception>>();
        for (int i = 0; i < 3; i++)
            batch.AddTask(done => ready.Writer.TryWrite(done));

        var run = Task.Run(() => batch.RunAsync());
        var a = await ready.Reader.ReadAsync().AsTask().WaitAsync(Limit);
        var b = await ready.Reader.ReadAsync().AsTask().WaitAsync(Limit);
        var expected = new InvalidOperationException();
        b(expected);
        Assert.Same(expected, await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Limit)));
        a(null!);
        Assert.False(ready.Reader.TryRead(out _));
    }

    [Fact]
    public async Task CollectAsync_DirectValues_AllowNullAndIgnoreLateWrites()
    {
        var pending = new TaskCompletionSource<Action<Exception?, string?>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = Parallel.CollectAsync<string?>([
            done => pending.SetResult(done),
            done => { done(null, null); second.SetResult(); }
        ]);

        await second.Task.WaitAsync(Limit);
        Assert.False(run.IsCompleted);
        var first = await pending.Task.WaitAsync(Limit);
        first(null, "first");
        var results = await run.WaitAsync(Limit);
        first(null, "late");
        Assert.Equal("first", results[0]);
        Assert.Null(results[1]);
    }

    [Fact]
    public async Task CollectAsync_SynchronousThrowStopsBoundedQueue()
    {
        int queued = 0;
        var error = new FormatException();
        var run = Parallel.CollectAsync<int>([
            _ => throw error,
            done => { queued++; done(null, 2); }
        ], new ParallelOptions { MaxConcurrency = 1 });
        Assert.Same(error, await Assert.ThrowsAsync<FormatException>(() => run.WaitAsync(Limit)));
        Assert.Equal(0, queued);
    }

    [Fact]
    public async Task CollectAsync_CancelsPendingAndQueuedWork()
    {
        using var cts = new CancellationTokenSource();
        int queued = 0;
        var pending = new TaskCompletionSource<Action<Exception?, int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = Parallel.CollectAsync<int>([
            done => pending.SetResult(done),
            done => { queued++; done(null, 2); }
        ], new ParallelOptions { MaxConcurrency = 1 }, cts.Token);
        var late = await pending.Task.WaitAsync(Limit);
        cts.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Limit));
        late(null, 1);
        Assert.Equal(cts.Token, error.CancellationToken);
        Assert.True(run.IsCanceled);
        Assert.Equal(0, queued);
    }

    [Fact]
    public async Task EmptyBatch_AndPreCancelledBatch_DoNotCallFactoryOrTasks()
    {
        var batch = new Parallel();
        Assert.Empty(await batch.RunAndCollectAsync<int>(_ => throw new Exception()));
        Assert.Empty(await Parallel.CollectAsync<int>([]));
        await batch.RunAsync();
        var ct = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => batch.RunAsync(ct));
        batch.AddTask(_ => throw new Exception());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            batch.RunAndCollectAsync<int>(_ => throw new Exception(), ct));
    }

    [Fact]
    public async Task Collect_FaultsOnMissingValueOrAdapterException()
    {
        var batch = new Parallel();
        batch.AddTask(done => done(null!));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            batch.RunAndCollectAsync<int>(_ => _ => { }).WaitAsync(Limit));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            batch.RunAndCollectAsync<int>(_ => null!).WaitAsync(Limit));
        await Assert.ThrowsAsync<FormatException>(() =>
            batch.RunAndCollectAsync<int>(_ => throw new FormatException()).WaitAsync(Limit));
        await Assert.ThrowsAsync<FormatException>(() =>
            batch.RunAndCollectAsync<int>(_ => _ => throw new FormatException()).WaitAsync(Limit));
    }

    [Fact]
    public async Task Collect_TaskErrorBypassesAdapter()
    {
        var batch = new Parallel();
        var error = new FormatException();
        batch.AddTask(done => done(error));
        var run = batch.RunAndCollectAsync<int>(_ => _ => throw new Exception());
        Assert.Same(error, await Assert.ThrowsAsync<FormatException>(() => run.WaitAsync(Limit)));
    }

    [Fact]
    public async Task OverlappingRuns_UseIndependentSnapshots()
    {
        var batch = new Parallel();
        int visits = 0;
        var first = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        batch.AddTask(done =>
        {
            if (!first.TrySetResult(done)) done(null!);
        });
        var original = batch.RunAsync();
        var finish = await first.Task.WaitAsync(Limit);
        batch.AddTask(done => { visits++; done(null!); });
        await batch.RunAsync().WaitAsync(Limit);
        Assert.False(original.IsCompleted);
        finish(null!);
        await original.WaitAsync(Limit);
        Assert.Equal(1, visits);
    }

    [Fact]
    public async Task NegativeConcurrencyIsRejected()
    {
        var batch = new Parallel(new ParallelOptions { MaxConcurrency = -1 });
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => batch.RunAsync());
    }
}
