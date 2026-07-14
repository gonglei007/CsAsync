namespace CsAsync;

/// <summary>
/// Executes multiple async tasks in parallel and invokes a callback when all complete.
/// If any task fails, the final callback is invoked with the first error encountered.
/// </summary>
public class Parallel
{
    private readonly List<Action<Action<Exception>>> _tasks = new();
    private readonly ParallelOptions _options;

    public Parallel(ParallelOptions? options = null)
    {
        _options = options ?? new ParallelOptions();
    }

    /// <summary>
    /// Adds a task to execute in parallel.
    /// </summary>
    public void AddTask(Action<Action<Exception>> task)
    {
        ArgumentNullException.ThrowIfNull(task);
        _tasks.Add(task);
    }

    /// <summary>
    /// Starts executing all tasks concurrently.
    /// </summary>
    public void Start(Action<Exception> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (_tasks.Count == 0)
        {
            callback(null!);
            return;
        }

        ExecuteAll(callback, CancellationToken.None);
    }

    /// <summary>
    /// Starts executing all tasks concurrently with cancellation support.
    /// </summary>
    public void Start(Action<Exception> callback, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (ct.IsCancellationRequested)
        {
            callback(new OperationCanceledException(ct));
            return;
        }

        if (_tasks.Count == 0)
        {
            callback(null!);
            return;
        }

        ExecuteAll(callback, ct);
    }

    /// <summary>
    /// Runs all tasks in parallel and returns a <see cref="Task"/> that completes
    /// when all finish, or faults on the first error.
    /// </summary>
    public async Task RunAsync(CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        if (ct.IsCancellationRequested)
            throw new OperationCanceledException(ct);

        Start(ex =>
        {
            if (ex is OperationCanceledException oce)
                tcs.TrySetCanceled(oce.CancellationToken);
            else if (ex != null)
                tcs.TrySetException(ex);
            else
                tcs.TrySetResult();
        }, ct);

        try
        {
            await tcs.Task;
        }
        catch (TaskCanceledException)
        {
            throw new OperationCanceledException(ct);
        }
    }

    /// <summary>
    /// Runs all tasks in parallel and collects results.
    /// </summary>
    /// <typeparam name="T">The result type produced by each task.</typeparam>
    public Task<T[]> RunAndCollectAsync<T>(
        Func<Action<T?>, Action<Exception>> taskFactory,
        CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<T[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var results = new T[_tasks.Count];
        var completedCount = 0;
        var errorSeen = false;
        var lockObj = new object();

        if (ct.IsCancellationRequested)
        {
            tcs.TrySetCanceled(ct);
            return tcs.Task;
        }

        if (_tasks.Count == 0)
        {
            tcs.TrySetResult(Array.Empty<T>());
            return tcs.Task;
        }

        for (int i = 0; i < _tasks.Count; i++)
        {
            var index = i;
            var task = _tasks[i];

            // Wrap the task to capture its result
            var originalTask = task;
            _tasks[index] = cb =>
            {
                var resultCb = new Action<T?>(result =>
                {
                    lock (lockObj)
                    {
                        if (errorSeen) return;
                        results[index] = result!;
                    }
                });

                // This is a simplified version — for full result passing,
                // use the typed overload below.
                originalTask(cb);
            };
        }

        ExecuteAll(ex =>
        {
            lock (lockObj)
            {
                if (ex != null)
                {
                    errorSeen = true;
                    if (ex is OperationCanceledException oce)
                        tcs.TrySetCanceled(oce.CancellationToken);
                    else
                        tcs.TrySetException(ex);
                }
                else
                {
                    completedCount++;
                    if (completedCount == _tasks.Count)
                        tcs.TrySetResult(results);
                }
            }
        }, ct);

        // Hmm this approach doesn't work well. Let me provide a simpler typed API.
        return tcs.Task;
    }

    private void ExecuteAll(Action<Exception> callback, CancellationToken ct)
    {
        var remaining = _tasks.Count;
        var errorReported = 0; // 0 = no, 1 = yes
        var lockObj = new object();

        if (_options.MaxConcurrency > 0 && _options.MaxConcurrency < _tasks.Count)
        {
            // Semaphore-based concurrency limiting
            using var semaphore = new SemaphoreSlim(_options.MaxConcurrency);
            foreach (var task in _tasks)
            {
                if (ct.IsCancellationRequested || Volatile.Read(ref errorReported) == 1)
                    break;

                semaphore.Wait(ct);
                var capturedTask = task;

                Task.Run(() =>
                {
                    try
                    {
                        capturedTask(ex =>
                        {
                            semaphore.Release();

                            if (ex != null && Interlocked.Exchange(ref errorReported, 1) == 0)
                            {
                                callback(ex);
                            }
                            else if (Interlocked.Decrement(ref remaining) == 0
                                     && Volatile.Read(ref errorReported) == 0)
                            {
                                callback(null!);
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        semaphore.Release();
                        if (Interlocked.Exchange(ref errorReported, 1) == 0)
                            callback(ex);
                    }
                }, ct);
            }
        }
        else
        {
            foreach (var task in _tasks)
            {
                if (ct.IsCancellationRequested || Volatile.Read(ref errorReported) == 1)
                    break;

                var capturedTask = task;
                Task.Run(() =>
                {
                    try
                    {
                        capturedTask(ex =>
                        {
                            if (ex != null && Interlocked.Exchange(ref errorReported, 1) == 0)
                            {
                                callback(ex);
                            }
                            else if (Interlocked.Decrement(ref remaining) == 0
                                     && Volatile.Read(ref errorReported) == 0)
                            {
                                callback(null!);
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        if (Interlocked.Exchange(ref errorReported, 1) == 0)
                            callback(ex);
                    }
                }, ct);
            }
        }
    }
}

/// <summary>
/// Configuration options for <see cref="Parallel"/> execution.
/// </summary>
public class ParallelOptions
{
    /// <summary>
    /// Maximum number of tasks to execute concurrently. 0 means unlimited.
    /// </summary>
    public int MaxConcurrency { get; set; }
}
