namespace CsAsync;

/// <summary>
/// Repeatedly executes an asynchronous operation while a test condition remains true.
/// The test is re-evaluated before each iteration.
/// </summary>
public class Whilst
{
    private readonly Func<bool> _test;
    private readonly Action<Action<Exception>> _fn;

    /// <summary>
    /// Creates a new Whilst loop.
    /// </summary>
    /// <param name="test">Condition evaluated before each iteration. Return false to stop.</param>
    /// <param name="fn">The async action to execute per iteration. Invoke the callback to proceed.</param>
    public Whilst(Func<bool> test, Action<Action<Exception>> fn)
    {
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _fn = fn ?? throw new ArgumentNullException(nameof(fn));
    }

    /// <summary>
    /// Starts the loop.
    /// </summary>
    public void Start(Action<Exception> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ExecuteLoop(callback, CancellationToken.None);
    }

    /// <summary>
    /// Starts the loop with cancellation support.
    /// </summary>
    public void Start(Action<Exception> callback, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (ct.IsCancellationRequested)
        {
            callback(new OperationCanceledException(ct));
            return;
        }

        ExecuteLoop(callback, ct);
    }

    /// <summary>
    /// Runs the loop and returns a <see cref="Task"/> that completes when the
    /// condition becomes false or an error occurs.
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

    private void ExecuteLoop(Action<Exception> callback, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            callback(new OperationCanceledException(ct));
            return;
        }

        if (!_test())
        {
            callback(null!);
            return;
        }

        // Schedule on Task.Run to prevent stack overflow from synchronous callbacks.
        Task.Run(() =>
        {
            _fn(ex =>
            {
                if (ex != null)
                    callback(ex);
                else
                    ExecuteLoop(callback, ct);
            });
        }, ct);
    }
}
