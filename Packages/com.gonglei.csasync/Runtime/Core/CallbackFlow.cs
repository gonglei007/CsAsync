#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace CsAsync
{
    internal static class CallbackFlow
    {
        public static void Start(Func<CancellationToken, Task> run, Action<Exception> callback, CancellationToken ct)
        {
            if (callback is null) throw new ArgumentNullException(nameof(callback));
            _ = NotifyAsync(run(ct), callback);
        }

        private static async Task NotifyAsync(Task run, Action<Exception> callback)
        {
            Exception? error = null;
            try
            {
                await run.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            // A throwing consumer must never be mistaken for a failed step and called twice.
            callback(error!);
        }

        public static Task InvokeAsync(Action<Action<Exception>> step, CancellationToken ct, TimeSpan? timeout = null)
            => InvokeAsync<bool>(done => step(error => done(error, true)), ct, timeout);

        public static async Task<T> InvokeAsync<T>(
            Action<Action<Exception?, T>> step, CancellationToken ct, TimeSpan? timeout = null)
        {
            ct.ThrowIfCancellationRequested();
            // One completion gate per attempt. A late callback cannot affect a retry or the next run.
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = ct.Register(() => completion.TrySetException(new OperationCanceledException(ct)));
            using var timer = timeout is null ? null : new Timer(
                _ => completion.TrySetException(new TimeoutException($"Task timed out after {timeout}.")),
                null, timeout.Value, Timeout.InfiniteTimeSpan);

            // Never wait for the delegate to return before observing cancellation or timeout.
            _ = Task.Run(() =>
            {
                if (completion.Task.IsCompleted || ct.IsCancellationRequested) return;
                try
                {
                    step((error, value) =>
                    {
                        if (error is null) completion.TrySetResult(value);
                        else completion.TrySetException(error);
                    });
                }
                catch (Exception ex)
                {
                    completion.TrySetException(ex);
                }
            });

            return await completion.Task.ConfigureAwait(false);
        }

        public static async Task LoopAsync(
            Func<bool> test, Action<Action<Exception>> body, bool runFirst, CancellationToken ct)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (!runFirst && !test()) return;
                runFirst = false;
                await InvokeAsync(body, ct).ConfigureAwait(false);
            }
        }
    }
}
