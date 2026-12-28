#nullable enable
using System;

namespace CsAsync
{
    /// <summary>
    /// Lightweight wrapper around a callback delegate for exception-based async completion.
    /// Used primarily for backward compatibility with the legacy callback-style API.
    /// Prefer using <see cref="Action{Exception}"/> directly in new code.
    /// </summary>
    public class TaskCallback
    {
        private readonly Action<Exception> _callback;

        public TaskCallback(Action<Exception> callback)
        {
            _callback = callback ?? throw new ArgumentNullException(nameof(callback));
        }

        public void DoCallback(Exception? e)
        {
            _callback(e!);
        }
    }
}
