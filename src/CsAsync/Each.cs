namespace CsAsync;

/// <summary>
/// Iterates over a collection, executing an asynchronous operation for each item
/// sequentially. Stops on the first error.
/// </summary>
/// <typeparam name="T">The type of items in the collection.</typeparam>
public class Each<T>
{
    private readonly IEnumerable<T> _items;
    private readonly Action<T, Action<Exception>> _iterator;

    /// <summary>
    /// Creates a new Each iterator.
    /// </summary>
    /// <param name="items">The collection to iterate over.</param>
    /// <param name="iterator">
    /// The async action to execute per item. Receives the item and a callback
    /// to invoke on completion. Pass an <see cref="Exception"/> to the callback on error.
    /// </param>
    public Each(IEnumerable<T> items, Action<T, Action<Exception>> iterator)
    {
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _iterator = iterator ?? throw new ArgumentNullException(nameof(iterator));
    }

    /// <summary>
    /// Starts iterating over the collection.
    /// </summary>
    public void Start(Action<Exception> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ExecuteLoop(_items.GetEnumerator(), callback, CancellationToken.None);
    }

    /// <summary>
    /// Starts iterating with cancellation support.
    /// </summary>
    public void Start(Action<Exception> callback, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(callback);

        if (ct.IsCancellationRequested)
        {
            callback(new OperationCanceledException(ct));
            return;
        }

        ExecuteLoop(_items.GetEnumerator(), callback, ct);
    }

    /// <summary>
    /// Runs the iteration and returns a <see cref="Task"/> that completes when
    /// all items have been processed or an error occurs.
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

    private void ExecuteLoop(IEnumerator<T> enumerator, Action<Exception> callback, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            enumerator.Dispose();
            callback(new OperationCanceledException(ct));
            return;
        }

        if (!enumerator.MoveNext())
        {
            enumerator.Dispose();
            callback(null!);
            return;
        }

        var item = enumerator.Current;

        // Schedule on Task.Run to prevent stack overflow from synchronous callbacks.
        Task.Run(() =>
        {
            _iterator(item, ex =>
            {
                if (ex != null)
                {
                    enumerator.Dispose();
                    callback(ex);
                }
                else
                {
                    ExecuteLoop(enumerator, callback, ct);
                }
            });
        }, ct);
    }
}

/// <summary>
/// Non-generic Each for backward compatibility. Prefer <see cref="Each{T}"/>.
/// </summary>
[Obsolete("Use Each<T> for type safety.")]
public class Each : Each<object>
{
    /// <summary>
    /// Creates a non-generic Each iterator.
    /// </summary>
    public Each(object[] items, Action<object, Action<Exception>> iterator)
        : base(items, iterator)
    {
    }
}
