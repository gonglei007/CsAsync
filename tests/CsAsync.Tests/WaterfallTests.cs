namespace CsAsync.Tests;

public class WaterfallTests
{
    [Fact]
    public async Task RunAsync_ExecutesTasksSequentially()
    {
        var results = new List<int>();
        var waterfall = new Waterfall();

        waterfall.AddTask((Action<Exception> cb) => { results.Add(1); cb(null!); });
        waterfall.AddTask((Action<Exception> cb) => { results.Add(2); cb(null!); });
        waterfall.AddTask((Action<Exception> cb) => { results.Add(3); cb(null!); });

        await waterfall.RunAsync();

        Assert.Equal([1, 2, 3], results);
    }

    [Fact]
    public async Task RunAsync_StopsOnFirstError()
    {
        var results = new List<int>();
        var waterfall = new Waterfall();

        waterfall.AddTask((Action<Exception> cb) => { results.Add(1); cb(null!); });
        waterfall.AddTask((Action<Exception> cb) => { cb(new InvalidOperationException("test error")); });
        waterfall.AddTask((Action<Exception> cb) => { results.Add(3); cb(null!); });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => waterfall.RunAsync());
        Assert.Equal("test error", ex.Message);
        Assert.Single(results);
    }

    [Fact]
    public async Task RunAsync_EmptyTasks_Succeeds()
    {
        var waterfall = new Waterfall();
        await waterfall.RunAsync();
    }

    [Fact]
    public async Task RunAsync_SupportsCancellation()
    {
        using var cts = new CancellationTokenSource();
        var waterfall = new Waterfall();

        waterfall.AddTask((Action<Exception> cb) =>
        {
            cts.Cancel();
            cb(null!);
        });
        waterfall.AddTask((Action<Exception> cb) => cb(null!));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            waterfall.RunAsync(cts.Token));
    }

    [Fact]
    public async Task RunAsync_PreCanceled_ThrowsImmediately()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var waterfall = new Waterfall();
        waterfall.AddTask((Action<Exception> cb) => cb(null!));

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            waterfall.RunAsync(cts.Token));
    }

    [Fact]
    public async Task RunAsync_TimeoutPerTask_ThrowsTimeoutException()
    {
        var options = new WaterfallOptions { TimeoutPerTask = TimeSpan.FromMilliseconds(100) };
        var waterfall = new Waterfall(options);

        // Task that never calls callback (simulates hang)
        waterfall.AddTask((Action<Exception> _) => { /* never calls callback */ });

        await Assert.ThrowsAsync<TimeoutException>(() =>
            waterfall.RunAsync());
    }

    [Fact]
    public async Task RunAsync_RetryOnFailure_SucceedsAfterRetry()
    {
        var options = new WaterfallOptions { MaxRetriesPerTask = 2 };
        var waterfall = new Waterfall(options);
        var attempts = 0;

        waterfall.AddTask((Action<Exception> cb) =>
        {
            attempts++;
            if (attempts < 3)
                cb(new InvalidOperationException($"attempt {attempts} failed"));
            else
                cb(null!);
        });

        await waterfall.RunAsync();
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task RunAsync_RetryExhausted_ThrowsLastError()
    {
        var options = new WaterfallOptions { MaxRetriesPerTask = 1 };
        var waterfall = new Waterfall(options);

        waterfall.AddTask((Action<Exception> cb) => cb(new InvalidOperationException("persistent error")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            waterfall.RunAsync());
    }

    [Fact]
    public void Start_CallbackStyle_ExecutesAndCallsCallback()
    {
        var results = new List<int>();
        var waterfall = new Waterfall();
        var callbackCalled = false;

        waterfall.AddTask((Action<Exception> cb) => { results.Add(1); cb(null!); });
        waterfall.AddTask((Action<Exception> cb) => { results.Add(2); cb(null!); });

        waterfall.Start(ex =>
        {
            callbackCalled = true;
            Assert.Null(ex);
        });

        // Give async tasks time to complete
        Thread.Sleep(200);
        Assert.True(callbackCalled);
        Assert.Equal([1, 2], results);
    }

    [Fact]
    public void AddTask_NullTask_ThrowsArgumentNullException()
    {
        var waterfall = new Waterfall();
        Assert.Throws<ArgumentNullException>(() =>
            waterfall.AddTask((Action<Action<Exception>>)null!));
    }

    [Fact]
    public void Start_NullCallback_ThrowsArgumentNullException()
    {
        var waterfall = new Waterfall();
        Assert.Throws<ArgumentNullException>(() =>
            waterfall.Start(null!));
    }

    [Fact]
    public void RemainingCount_ReflectsQueueState()
    {
        var waterfall = new Waterfall();
        Assert.Equal(0, waterfall.RemainingCount);

        waterfall.AddTask((Action<Exception> cb) => cb(null!));
        waterfall.AddTask((Action<Exception> cb) => cb(null!));
        Assert.Equal(2, waterfall.RemainingCount);
    }

    [Fact]
    public async Task RunAsync_SynchronousCallbacks_NoStackOverflow()
    {
        // Test that many synchronous tasks don't cause stack overflow
        var waterfall = new Waterfall();
        for (int i = 0; i < 10_000; i++)
        {
            waterfall.AddTask((Action<Exception> cb) => cb(null!));
        }

        await waterfall.RunAsync();
        // If we reach here without StackOverflowException, the test passes
    }

    [Fact]
    public async Task LegacyTaskCallback_AddTask_StillWorks()
    {
        var results = new List<int>();
        var waterfall = new Waterfall();

#pragma warning disable CS0618 // Type or member is obsolete
        waterfall.AddTask((TaskCallback cb) =>
        {
            results.Add(1);
            cb.DoCallback(null);
        });
#pragma warning restore CS0618

        await waterfall.RunAsync();
        Assert.Single(results);
    }
}
