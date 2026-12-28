#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace CsAsync
{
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
    /// Only ordinary failures can be retried. Cancellation and timeout are terminal.
    /// </summary>
    public class Waterfall
    {
        private int _running;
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
            if (task is null) throw new ArgumentNullException(nameof(task));
            lock (_tasks) _tasks.Enqueue(task);
        }

        /// <summary>
        /// Legacy AddTask overload accepting <see cref="TaskCallback"/>.
        /// </summary>
        [Obsolete("Use AddTask(Action<Action<Exception>>) instead.")]
        public void AddTask(Action<TaskCallback> task)
        {
            if (task is null) throw new ArgumentNullException(nameof(task));
            AddTask((Action<Exception> cb) => task(new TaskCallback(cb)));
        }

        public void Start(Action<Exception> callback) => Start(callback, CancellationToken.None);

        public void Start(Action<Exception> callback, CancellationToken ct)
            => CallbackFlow.Start(RunAsync, callback, ct);

        /// <summary>Number of queued steps, excluding the current attempt.</summary>
        public int RemainingCount
        {
            get { lock (_tasks) return _tasks.Count; }
        }

        public async Task RunAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var timeout = _options.TimeoutPerTask;
            int retries = _options.MaxRetriesPerTask;
            if (retries < 0)
                throw new ArgumentOutOfRangeException(nameof(WaterfallOptions.MaxRetriesPerTask));
            if (timeout is { } duration && duration != Timeout.InfiniteTimeSpan &&
                (duration <= TimeSpan.Zero || duration.TotalMilliseconds > uint.MaxValue - 1))
                throw new ArgumentOutOfRangeException(nameof(WaterfallOptions.TimeoutPerTask));

            if (Interlocked.Exchange(ref _running, 1) != 0)
                throw new InvalidOperationException("This waterfall is already running.");

            try
            {
                while (true)
                {
                    Action<Action<Exception>> step;
                    lock (_tasks)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (_tasks.Count == 0) return;
                        step = _tasks.Dequeue();
                    }

                    for (int attempt = 0; ; attempt++)
                    {
                        try
                        {
                            await CallbackFlow.InvokeAsync(step, ct, timeout).ConfigureAwait(false);
                            break;
                        }
                        catch (Exception ex) when (attempt < retries &&
                            ex is not (OperationCanceledException or TimeoutException))
                        {
                            // Only retry an explicitly failed attempt. Its callbacks are now inert.
                            ct.ThrowIfCancellationRequested();
                        }
                    }
                }
            }
            finally
            {
                Volatile.Write(ref _running, 0);
            }
        }
    }
}
