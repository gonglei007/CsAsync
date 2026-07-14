namespace CsAsync;

/// <summary>
/// Options for configuring Waterfall behavior.
/// </summary>
public class WaterfallOptions
{
    /// <summary>
    /// Per-task timeout. If a task does not call its callback within this duration,
    /// a <see cref="TimeoutException"/> is raised. Null means no timeout.
    /// </summary>
    public TimeSpan? TimeoutPerTask { get; set; }

    /// <summary>
    /// Maximum number of retries per task on failure. Default is 0 (no retry).
    /// </summary>
    public int MaxRetriesPerTask { get; set; }
}

/// <summary>
/// Executes tasks sequentially in a waterfall pattern.
/// Each task invokes its callback to proceed to the next task.
/// If any task reports an error, the waterfall terminates immediately.
/// </summary>
public class Waterfall
{
    private readonly Queue<Action<Action<Exception>>> _tasks = new();
    private readonly WaterfallOptions _options;

    public Waterfall(WaterfallOptions? options = null)
    {
        _options = options ?? new WaterfallOptions();
    }

    /// <summary>
    /// Adds a task to the waterfall. The task receives a callback that must be invoked
    /// to signal completion. Pass an <see cref="Exception"/> to the callback on error.
    /// </summary>
    public void AddTask(Action<Action<Exception>> task)
    {
        ArgumentNullException.ThrowIfNull(task);
        _tasks.Enqueue(task);
    }

    /// <summary>
    /// Legacy AddTask overload accepting <see cref="TaskCallback"/>.
    /// </summary>
    [Obsolete("Use AddTask(Action<Action<Exception>>) instead.")]
    public void AddTask(Action<TaskCallback> task)
    {
        ArgumentNullException.ThrowIfNull(task);
        _tasks.Enqueue(cb => task(new TaskCallback(cb)));
    }

    /// <summary>
    /// Starts executing all queued tasks sequentially.
    /// </summary>
    public void Start(Action<Exception> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (_tasks.Count == 0)
        {
            callback(null!);
            return;
        }

        ExecuteNext(callback, CancellationToken.None);
    }

    /// <summary>
    /// Starts executing all queued tasks sequentially with cancellation support.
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

        ExecuteNext(callback, ct);
    }

    /// <summary>
    /// Runs the waterfall and returns a <see cref="Task"/> that completes when all
    /// tasks finish, or faults on the first error.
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
    /// Returns the number of tasks remaining in the queue (including the currently executing task).
    /// </summary>
    public int RemainingCount => _tasks.Count;

    private void ExecuteNext(Action<Exception> finalCallback, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            finalCallback(new OperationCanceledException(ct));
            return;
        }

        var task = _tasks.Dequeue();
        var retriesLeft = _options.MaxRetriesPerTask;

        // Schedule on Task.Run to avoid stack overflow when callbacks complete synchronously.
        Task.Run(() =>
        {
            ExecuteWithRetry(task, retriesLeft, finalCallback, ct);
        }, ct);
    }

    private void ExecuteWithRetry(
        Action<Action<Exception>> task, int retriesLeft,
        Action<Exception> finalCallback, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            finalCallback(new OperationCanceledException(ct));
            return;
        }

        var completed = false;
        Exception? capturedError = null;
        var lockObj = new object();

        // Set up timeout if configured
        Timer? timeoutTimer = null;
        if (_options.TimeoutPerTask.HasValue)
        {
            timeoutTimer = new Timer(_ =>
            {
                lock (lockObj)
                {
                    if (!completed)
                    {
                        completed = true;
                        capturedError = new TimeoutException(
                            $"Task timed out after {_options.TimeoutPerTask.Value.TotalSeconds:F1}s.");
                        finalCallback(capturedError);
                    }
                }
            }, null, _options.TimeoutPerTask.Value, Timeout.InfiniteTimeSpan);
        }

        try
        {
            task(ex =>
            {
                lock (lockObj)
                {
                    if (completed) return;
                    completed = true;
                    timeoutTimer?.Dispose();

                    if (ex != null)
                    {
                        if (retriesLeft > 0)
                        {
                            // Retry: decrement counter and re-execute
                            ExecuteWithRetry(task, retriesLeft - 1, finalCallback, ct);
                        }
                        else
                        {
                            finalCallback(ex);
                        }
                    }
                    else
                    {
                        // Success: proceed to next task or finish
                        if (_tasks.Count == 0)
                            finalCallback(null!);
                        else
                            ExecuteNext(finalCallback, ct);
                    }
                }
            });
        }
        catch (Exception ex)
        {
            lock (lockObj)
            {
                if (completed) return;
                completed = true;
                timeoutTimer?.Dispose();

                if (retriesLeft > 0)
                    ExecuteWithRetry(task, retriesLeft - 1, finalCallback, ct);
                else
                    finalCallback(ex);
            }
        }
    }
}
