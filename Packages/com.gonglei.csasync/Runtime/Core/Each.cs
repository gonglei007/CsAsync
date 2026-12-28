#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CsAsync
{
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

        public void Start(Action<Exception> callback) => Start(callback, CancellationToken.None);

        public void Start(Action<Exception> callback, CancellationToken ct)
            => CallbackFlow.Start(RunAsync, callback, ct);

        public async Task RunAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            using var enumerator = _items.GetEnumerator();
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (!enumerator.MoveNext()) return;
                var item = enumerator.Current;
                await CallbackFlow.InvokeAsync(done => _iterator(item, done), ct).ConfigureAwait(false);
            }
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

        /// <summary>Legacy constructor that starts iteration immediately.</summary>
        public Each(object[] items, Action<object, Action<Exception>> iterator, Action<Exception> callback)
            : this(items, iterator) => Start(callback);
    }
}
