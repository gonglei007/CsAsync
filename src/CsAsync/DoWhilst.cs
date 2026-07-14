namespace CsAsync;

/// <summary>
/// Like <see cref="Whilst"/>, but executes the body at least once before
/// evaluating the test condition.
/// </summary>
public class DoWhilst
{
    private readonly Func<bool> _test;
    private readonly Action<Action<Exception>> _fn;

    public DoWhilst(Func<bool> test, Action<Action<Exception>> fn)
    {
        _test = test ?? throw new ArgumentNullException(nameof(test));
        _fn = fn ?? throw new ArgumentNullException(nameof(fn));
    }

    public void Start(Action<Exception> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ExecuteOnce(callback, CancellationToken.None);
    }

    public void Start(Action<Exception> callback, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (ct.IsCancellationRequested)
        {
            callback(new OperationCanceledException(ct));
            return;
        }

        ExecuteOnce(callback, ct);
    }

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

    private void ExecuteOnce(Action<Exception> callback, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            callback(new OperationCanceledException(ct));
            return;
        }

        Task.Run(() =>
        {
            _fn(ex =>
            {
                if (ex != null)
                {
                    callback(ex);
                }
                else if (_test())
                {
                    ExecuteOnce(callback, ct);
                }
                else
                {
                    callback(null!);
                }
            });
        }, ct);
    }
}
