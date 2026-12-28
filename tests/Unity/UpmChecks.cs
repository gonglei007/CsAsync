using System;
using System.Threading;
using System.Threading.Tasks;
using CsAsync;
using CsAsync.Unity;
using UnityEngine;

public static class UpmChecks
{
    public static async Task RunAsync(int main, Action<bool, string> check)
    {
        using var session = UnityFlow.ForPlaySession();
        var inline = session.InvokeAsync(() => Thread.CurrentThread.ManagedThreadId);
        check(inline.IsCompleted && await inline == main, "inline-on-main");

        int worker = 0;
        int target = await Task.Run(() =>
        {
            worker = Thread.CurrentThread.ManagedThreadId;
            return session.InvokeAsync(() => Thread.CurrentThread.ManagedThreadId);
        });
        check(worker != main && target == main, "worker-to-main");

        bool rejected = await Task.Run(() =>
        {
            try { using var invalid = UnityFlow.ForPlaySession(); }
            catch (InvalidOperationException) { return true; }
            return false;
        });
        check(rejected, "worker-capture-rejected");

        var expected = new FormatException();
        var failed = new Waterfall();
        failed.AddTask(session.Step(() => throw expected));
        bool propagated = false;
        try { await failed.RunAsync(session.Token); }
        catch (FormatException error) { propagated = error == expected; }
        check(propagated, "step-exception");

        var go = new GameObject("owner");
        var owner = go.AddComponent<SmokeOwner>();
        using var scope = UnityFlow.For(owner);
        var sequence = new Waterfall();
        sequence.AddTask(scope.Step(() => go.name = "applied"));
        await sequence.RunAsync(scope.Token);
        check(go.name == "applied", "waterfall-step");

        owner.enabled = false;
        check(!scope.Token.IsCancellationRequested, "disable-keeps-lifetime");
        int writes = 0;
        var pending = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        sequence.AddTask((Action<Exception> done) => pending.SetResult(done));
        sequence.AddTask(scope.Step(() => writes++));
        var run = sequence.RunAsync(scope.Token);
        var late = await pending.Task;
        UnityEngine.Object.Destroy(go);
        bool cancelled = false;
        try { await run; }
        catch (OperationCanceledException ex) { cancelled = ex.CancellationToken == scope.Token; }
        late(null);
        check(cancelled && run.IsCanceled && writes == 0 && !session.Token.IsCancellationRequested,
            "destroy-cancels-owner-only");

        using (var caller = new CancellationTokenSource())
        using (var linked = UnityFlow.ForPlaySession(caller.Token))
        {
            caller.Cancel();
            var skipped = linked.InvokeAsync(() => writes++);
            try { await skipped; } catch (OperationCanceledException) { }
            check(skipped.IsCanceled && writes == 0, "caller-cancellation");
        }

        // Post and cancel before Unity pumps another frame. No blocking on main-thread work.
        var disposed = UnityFlow.ForPlaySession();
        using (var posted = new ManualResetEventSlim())
        {
            var dispatch = Task.Run(() =>
            {
                var queued = disposed.InvokeAsync(() => writes++);
                disposed.Dispose();
                posted.Set();
                return queued;
            });
            if (!posted.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Worker did not post");
            try { await dispatch; } catch (OperationCanceledException) { }
            disposed.Dispose();
            await Task.Yield();
            check(dispatch.IsCanceled && writes == 0, "dispose-before-dispatch");
        }

        var sample = new GameObject("sample");
        sample.AddComponent<CsAsyncExample>();
        for (int i = 0; i < 300 && sample.name != "CsAsync Score 42"; i++) await Task.Yield();
        check(sample.name == "CsAsync Score 42", "package-sample");
        UnityEngine.Object.Destroy(sample);

        // Leave this scope alive so the real exit signal, not Dispose, cancels it.
        var untilExit = UnityFlow.ForPlaySession();
        untilExit.Token.Register(() => Debug.Log("CSASYNC OK play-session-exit"));
    }
}
