#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CsAsync
{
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

        public void Start(Action<Exception> callback) => Start(callback, CancellationToken.None);

        public void Start(Action<Exception> callback, CancellationToken ct)
            => CallbackFlow.Start(RunAsync, callback, ct);

        public Task RunAsync(CancellationToken ct = default)
            => CallbackFlow.LoopAsync(_test, _fn, runFirst: true, ct);
    }
}
