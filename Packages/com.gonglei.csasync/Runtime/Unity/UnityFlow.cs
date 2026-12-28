#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace CsAsync.Unity
{
    /// <summary>Dispatches synchronous work to the captured play session's main thread.</summary>
#if UNITY_6000_7_OR_NEWER
    // SubsystemRegistration refreshes the thread ID even when domain reload is off.
    [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class UnityFlow : IDisposable
    {
        private static int _playThread;
        private readonly int _thread;
        private readonly SynchronizationContext _context;
        private readonly CancellationTokenSource _lifetime;
        private int _disposed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BeginSession()
        {
            Volatile.Write(ref _playThread, Thread.CurrentThread.ManagedThreadId);
        }

        private static void RequireMainThread()
        {
            // Check the managed ID before touching Unity APIs on a possible worker.
            if (Thread.CurrentThread.ManagedThreadId != Volatile.Read(ref _playThread) ||
                !Application.isPlaying || SynchronizationContext.Current == null)
                throw new InvalidOperationException("Create UnityFlow on Unity's main thread in Play Mode.");
        }

        private UnityFlow(CancellationToken owner, CancellationToken caller)
        {
            _context = SynchronizationContext.Current!;
            _thread = Thread.CurrentThread.ManagedThreadId;
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(
                Application.exitCancellationToken, owner, caller);
            Token = _lifetime.Token;
        }

        /// <summary>Cancel on owner destruction, play session exit, caller cancellation or disposal.</summary>
        public static UnityFlow For(MonoBehaviour owner, CancellationToken ct = default)
        {
            RequireMainThread();
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            return new UnityFlow(owner.destroyCancellationToken, ct);
        }

        /// <summary>Cancel on play session exit, caller cancellation or disposal.</summary>
        public static UnityFlow ForPlaySession(CancellationToken ct = default)
        {
            RequireMainThread();
            return new UnityFlow(default, ct);
        }

        /// <summary>Pass this token to RunAsync or Start to cancel waits for legacy callbacks.</summary>
        public CancellationToken Token { get; }

        public Task InvokeAsync(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return InvokeAsync(() => { action(); return true; });
        }

        /// <summary>Run inline on the captured thread, otherwise post. Cancellation can win until entry.</summary>
        public async Task<T> InvokeAsync<T>(Func<T> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            Token.ThrowIfCancellationRequested();
            if (Thread.CurrentThread.ManagedThreadId == _thread) return action();

            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            int claimed = 0;
            using var registration = Token.Register(() =>
            {
                if (Interlocked.CompareExchange(ref claimed, 1, 0) == 0)
                    result.TrySetCanceled(Token);
            });
            _context.Post(_ =>
            {
                if (Interlocked.CompareExchange(ref claimed, 1, 0) != 0) return;
                try
                {
                    Token.ThrowIfCancellationRequested();
                    result.TrySetResult(action());
                }
                catch (Exception error)
                {
                    result.TrySetException(error);
                }
            }, null);
            return await result.Task.ConfigureAwait(false);
        }

        /// <summary>Adapt a synchronous main-thread action for Waterfall or Parallel.</summary>
        public Action<Action<Exception>> Step(Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return done => _ = CompleteAsync(action, done);
        }

        private async Task CompleteAsync(Action action, Action<Exception> done)
        {
            Exception? error = null;
            try
            {
                await InvokeAsync(action).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            done(error!);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { _lifetime.Cancel(); }
            finally { _lifetime.Dispose(); }
        }
    }
}
