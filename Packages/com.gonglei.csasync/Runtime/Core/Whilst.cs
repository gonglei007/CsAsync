#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CsAsync
{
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

        /// <summary>Legacy constructor that starts the loop immediately.</summary>
        [Obsolete("Use Start(callback) or RunAsync() instead.")]
        public Whilst(Func<bool> test, Action<Action<Exception>> fn, Action<Exception> callback)
            : this(test, fn) => Start(callback);

        public void Start(Action<Exception> callback) => Start(callback, CancellationToken.None);

        public void Start(Action<Exception> callback, CancellationToken ct)
            => CallbackFlow.Start(RunAsync, callback, ct);

        public Task RunAsync(CancellationToken ct = default)
            => CallbackFlow.LoopAsync(_test, _fn, runFirst: false, ct);
    }
}
