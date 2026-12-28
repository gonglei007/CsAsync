namespace CsAsync.Tests;

public class EachTests
{
    [Fact]
    public async Task RunAsync_IteratesAllItems()
    {
        var results = new List<string>();
        var items = new[] { "a", "b", "c" };

        var each = new Each<string>(items, (item, cb) =>
        {
            results.Add(item);
            cb(null!);
        });

        await each.RunAsync();
        Assert.Equal(["a", "b", "c"], results);
    }

    [Fact]
    public async Task RunAsync_EmptyCollection_CompletesImmediately()
    {
        var executed = false;
        var each = new Each<string>(Array.Empty<string>(), (_, cb) =>
        {
            executed = true;
            cb(null!);
        });

        await each.RunAsync();
        Assert.False(executed);
    }

    [Fact]
    public async Task RunAsync_StopsOnFirstError()
    {
        var results = new List<string>();
        var each = new Each<string>(["a", "b", "c"], (item, cb) =>
        {
            if (item == "b")
                cb(new InvalidOperationException("error on b"));
            else
            {
                results.Add(item);
                cb(null!);
            }
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            each.RunAsync());
        Assert.Equal("error on b", ex.Message);
        Assert.Equal(["a"], results);
    }

    [Fact]
    public async Task RunAsync_Cancellation_StopsIteration()
    {
        using var cts = new CancellationTokenSource();
        var results = new List<int>();

        var each = new Each<int>(Enumerable.Range(1, 100), (item, cb) =>
        {
            results.Add(item);
            if (item == 3)
                cts.Cancel();
            cb(null!);
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            each.RunAsync(cts.Token));
        Assert.Equal([1, 2, 3], results);
    }

    [Fact]
    public async Task RunAsync_GenericTypeSafety_PreservesTypes()
    {
        var results = new List<DateTime>();
        var dates = new[] { new DateTime(2024, 1, 1), new DateTime(2024, 6, 15) };

        var each = new Each<DateTime>(dates, (item, cb) =>
        {
            results.Add(item);
            cb(null!);
        });

        await each.RunAsync();
        Assert.Equal(dates, results);
    }

    [Fact]
    public void Constructor_NullItems_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new Each<string>(null!, (_, _) => { }));
    }

    [Fact]
    public void Constructor_NullIterator_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new Each<string>([], null!));
    }

    [Fact]
    public void Start_NullCallback_ThrowsArgumentNullException()
    {
        var each = new Each<string>([], (_, _) => { });
        Assert.Throws<ArgumentNullException>(() =>
            each.Start(null!));
    }

    [Fact]
    public async Task RunAsync_SynchronousCallbacks_NoStackOverflow()
    {
        var items = Enumerable.Range(0, 10_000).ToList();
        var processed = 0;

        var each = new Each<int>(items, (_, cb) =>
        {
            processed++;
            cb(null!);
        });

        await each.RunAsync();
        Assert.Equal(10_000, processed);
    }

    [Fact]
    public async Task Start_CallbackStyle_InvokesCallbackOnCompletion()
    {
        var finished = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var each = new Each<string>(["test"], (item, cb) =>
        {
            cb(null!);
        });

        each.Start(error => finished.SetResult(error));
        Assert.Null(await finished.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
