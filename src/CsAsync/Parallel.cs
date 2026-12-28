namespace CsAsync;

/// <summary>Runs a snapshot of registered tasks, stopping on the first error.</summary>
public class Parallel
{
    private readonly List<Action<Action<Exception>>> _tasks = new();
    private readonly ParallelOptions _options;

    public Parallel(ParallelOptions? options = null)
    {
        _options = options ?? new ParallelOptions();
    }

    public void AddTask(Action<Action<Exception>> task)
    {
        ArgumentNullException.ThrowIfNull(task);
        lock (_tasks) _tasks.Add(task);
    }

    private Action<Action<Exception>>[] Snapshot()
    {
        lock (_tasks) return _tasks.ToArray();
    }

    public void Start(Action<Exception> callback) => Start(callback, CancellationToken.None);

    public void Start(Action<Exception> callback, CancellationToken ct)
        => CallbackFlow.Start(RunAsync, callback, ct);

    public Task RunAsync(CancellationToken ct = default)
    {
        var tasks = Snapshot();
        return RunBatchAsync(tasks.Length, _options, ct,
            async (index, token) => await CallbackFlow.InvokeAsync(tasks[index], token).ConfigureAwait(false));
    }

    /// <summary>
    /// Creates one adapter per registered task in registration order. On success the
    /// adapter receives null and must publish its value before returning. Errors bypass
    /// the adapter. Use CollectAsync for callbacks that directly produce a value.
    /// </summary>
    public async Task<T[]> RunAndCollectAsync<T>(
        Func<Action<T?>, Action<Exception>> taskFactory, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(taskFactory);
        ct.ThrowIfCancellationRequested();
        var tasks = Snapshot();
        var adapters = new Action<Exception>[tasks.Length];
        var values = new TaskCompletionSource<T>[tasks.Length];
        for (int i = 0; i < tasks.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var value = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            values[i] = value;
            adapters[i] = taskFactory(result => value.TrySetResult(result!))
                ?? throw new InvalidOperationException("The result factory returned a null adapter.");
        }

        var results = new T[tasks.Length];
        await RunBatchAsync(tasks.Length, _options, ct, async (index, token) =>
        {
            await CallbackFlow.InvokeAsync(tasks[index], token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            adapters[index](null!);
            if (!values[index].Task.IsCompletedSuccessfully)
                throw new InvalidOperationException("The adapter did not publish a result.");
            results[index] = await values[index].Task.ConfigureAwait(false);
        }).ConfigureAwait(false);
        return results;
    }

    /// <summary>Runs value-producing callbacks and returns results in input order.</summary>
    public static async Task<T[]> CollectAsync<T>(
        IEnumerable<Action<Action<Exception?, T>>> tasks,
        ParallelOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ct.ThrowIfCancellationRequested();
        var snapshot = tasks.ToArray();
        if (Array.Exists(snapshot, task => task is null))
            throw new ArgumentException("A task cannot be null.", nameof(tasks));

        var results = new T[snapshot.Length];
        await RunBatchAsync(snapshot.Length, options ?? new ParallelOptions(), ct, async (index, token) =>
        {
            results[index] = await CallbackFlow.InvokeAsync<T>(snapshot[index], token).ConfigureAwait(false);
        }).ConfigureAwait(false);
        return results;
    }

    private static async Task RunBatchAsync(int count, ParallelOptions options, CancellationToken ct,
        Func<int, CancellationToken, ValueTask> execute)
    {
        ct.ThrowIfCancellationRequested();
        int limit = options.MaxConcurrency;
        if (limit < 0) throw new ArgumentOutOfRangeException(nameof(ParallelOptions.MaxConcurrency));
        if (count == 0) return;

        // Each worker owns its slot until the callback settles. ForEachAsync cancels
        // the other workers' tokens on failure, including waits for missing callbacks.
        try
        {
            await System.Threading.Tasks.Parallel.ForEachAsync(Enumerable.Range(0, count),
                new System.Threading.Tasks.ParallelOptions
                {
                    CancellationToken = ct,
                    MaxDegreeOfParallelism = limit == 0 ? count : Math.Min(count, limit),
                    TaskScheduler = TaskScheduler.Default
                }, execute).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (ct.IsCancellationRequested)
        {
            // Keep the public callback's original cancellation type and caller token.
            throw new OperationCanceledException(ct);
        }
    }
}

/// <summary>Configuration options for <see cref="Parallel"/> execution.</summary>
public class ParallelOptions
{
    /// <summary>Maximum concurrent tasks per run. Zero means unlimited.</summary>
    public int MaxConcurrency { get; set; }
}
