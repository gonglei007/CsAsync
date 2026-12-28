namespace CsAsync.Tests;

public class WhilstTests
{
    [Fact]
    public async Task RunAsync_LoopsWhileConditionTrue()
    {
        var results = new List<int>();
        int counter = 0;

        var whilst = new Whilst(
            test: () => counter < 3,
            fn: cb =>
            {
                results.Add(counter);
                counter++;
                cb(null!);
            });

        await whilst.RunAsync();

        Assert.Equal([0, 1, 2], results);
    }

    [Fact]
    public async Task RunAsync_ConditionFalseInitially_SkipsBody()
    {
        var executed = false;
        var whilst = new Whilst(
            test: () => false,
            fn: cb =>
            {
                executed = true;
                cb(null!);
            });

        await whilst.RunAsync();
        Assert.False(executed);
    }

    [Fact]
    public async Task RunAsync_StopsOnError()
    {
        var executions = 0;
        var whilst = new Whilst(
            test: () => executions < 5,
            fn: cb =>
            {
                executions++;
                if (executions == 2)
                    cb(new InvalidOperationException("loop error"));
                else
                    cb(null!);
            });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            whilst.RunAsync());
        Assert.Equal("loop error", ex.Message);
        Assert.Equal(2, executions);
    }

    [Fact]
    public async Task RunAsync_Cancellation_StopsLoop()
    {
        using var cts = new CancellationTokenSource();
        var executions = 0;

        var whilst = new Whilst(
            test: () => true, // infinite loop
            fn: cb =>
            {
                executions++;
                if (executions >= 3)
                    cts.Cancel();
                cb(null!);
            });

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            whilst.RunAsync(cts.Token));
        Assert.True(executions >= 3);
    }

    [Fact]
    public void Constructor_NullTest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new Whilst(null!, _ => { }));
    }

    [Fact]
    public void Constructor_NullFn_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new Whilst(() => true, null!));
    }

    [Fact]
    public void Start_NullCallback_ThrowsArgumentNullException()
    {
        var whilst = new Whilst(() => false, _ => { });
        Assert.Throws<ArgumentNullException>(() =>
            whilst.Start(null!));
    }

    [Fact]
    public async Task RunAsync_SynchronousCallbacks_NoStackOverflow()
    {
        int counter = 0;
        var whilst = new Whilst(
            test: () => counter < 10_000,
            fn: cb =>
            {
                counter++;
                cb(null!);
            });

        await whilst.RunAsync();
        Assert.Equal(10_000, counter);
    }

    [Fact]
    public async Task Start_CallbackStyle_InvokesCallbackOnCompletion()
    {
        var finished = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var whilst = new Whilst(
            test: () => false,
            fn: _ => { });

        whilst.Start(error => finished.SetResult(error));
        Assert.Null(await finished.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
