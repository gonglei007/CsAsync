using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using CsAsync;
using UnityEngine;
using Batch = CsAsync.Parallel;
using Limits = CsAsync.ParallelOptions;

// The same legacy checks run against either a NuGet DLL or the UPM source package.
public static class Smoke
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static async void Start()
    {
        int exitCode = 1;
        try
        {
            var checks = RunAsync();
            if (await Task.WhenAny(checks, Task.Delay(30000)) != checks)
                throw new TimeoutException("Smoke checks did not complete");
            await checks;
            Debug.Log("CSASYNC PASS " + Application.platform + " " + Application.unityVersion);
            exitCode = 0;
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }
#if UNITY_EDITOR
        UnityEditor.SessionState.SetInt("CsAsync.Smoke.Exit", exitCode);
        UnityEditor.EditorApplication.ExitPlaymode();
#else
        Application.Quit(exitCode);
#endif
    }

    private static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
        Debug.Log("CSASYNC OK " + name);
    }

    private static async Task RunAsync()
    {
        int main = Thread.CurrentThread.ManagedThreadId;
#if CSASYNC_UPM
        Check(typeof(Waterfall).Assembly.GetName().Name == "CsAsync" &&
              typeof(CsAsync.Unity.UnityFlow).Assembly.GetName().Name == "CsAsync.Unity", "upm-assemblies");
#else
        var target = typeof(Waterfall).Assembly.GetCustomAttribute<TargetFrameworkAttribute>();
        Check(target?.FrameworkName == ".NETStandard,Version=v2.1", "netstandard2.1");
#endif

        int attempts = 0;
        var sequence = new Waterfall(new WaterfallOptions { MaxRetriesPerTask = 1 });
        sequence.AddTask((Action<Exception> done) =>
        {
            done(++attempts == 1 ? new Exception("retry") : null);
            done(new Exception("duplicate"));
        });
#pragma warning disable CS0618
        sequence.AddTask((TaskCallback done) => done.DoCallback(null));
#pragma warning restore CS0618
        var final = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        sequence.Start(error => final.TrySetResult(error));
        Check(await final.Task == null && attempts == 2 && sequence.RemainingCount == 0, "legacy-retry");

        int sum = 0;
        await new Each<int>(new[] { 1, 2 }, (item, done) => { sum += item; done(null); }).RunAsync();
        await new Whilst(() => sum < 5, done => { sum++; done(null); }).RunAsync();
        await new DoWhilst(() => false, done => { sum++; done(null); }).RunAsync();
        Check(sum == 6, "each-and-loops");

        var stalled = new Waterfall(new WaterfallOptions { TimeoutPerTask = TimeSpan.FromMilliseconds(250) });
        stalled.AddTask((Action<Exception> _) => { });
        bool timedOut = false;
        try { await stalled.RunAsync(); }
        catch (TimeoutException) { timedOut = true; }
        Check(timedOut, "timeout");

        var pending = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = new Batch(new Limits { MaxConcurrency = 1 });
        int queued = 0;
        batch.AddTask(done => pending.SetResult(done));
        batch.AddTask(done => { queued++; done(null); });
        using (var cancel = new CancellationTokenSource())
        {
            var run = batch.RunAsync(cancel.Token);
            var late = await pending.Task;
            cancel.Cancel();
            bool cancelled = false;
            try { await run; }
            catch (OperationCanceledException ex) { cancelled = ex.CancellationToken == cancel.Token; }
            late(null);
            Check(cancelled && run.IsCanceled && queued == 0, "cancel-late-callback");
        }

        var first = new TaskCompletionSource<Action<Exception, int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<Action<Exception, int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ordered = Batch.CollectAsync<int>(new Action<Action<Exception, int>>[]
        {
            done => first.SetResult(done),
            done => second.SetResult(done),
            done => { Interlocked.Increment(ref queued); done(null, 3); }
        }, new Limits { MaxConcurrency = 2 });
        var a = await first.Task;
        var b = await second.Task;
        Check(queued == 0 && !ordered.IsCompleted, "bounded-parallel");
        b(null, 2);
        a(null, 1);
        a(null, 99);
        var result = await ordered;
        Check(queued == 1 && result[0] == 1 && result[1] == 2 && result[2] == 3, "ordered-results");

        var adapter = new Batch();
        adapter.AddTask(done => done(null));
        adapter.AddTask(done => done(null));
        int slot = 0;
        var values = await adapter.RunAndCollectAsync<int>(publish =>
        {
            int index = ++slot;
            return _ => publish(index);
        });
        Check(values[0] == 1 && values[1] == 2, "result-adapters");

        var failure = new Batch();
        var waiting = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reject = new TaskCompletionSource<Action<Exception>>(TaskCreationOptions.RunContinuationsAsynchronously);
        failure.AddTask(_ => waiting.SetResult(true));
        failure.AddTask(done => reject.SetResult(done));
        var failed = failure.RunAsync();
        await waiting.Task;
        var expected = new FormatException();
        (await reject.Task)(expected);
        bool original = false;
        try { await failed; }
        catch (FormatException error) { original = error == expected; }
        Check(original, "fail-fast");
        Check(Thread.CurrentThread.ManagedThreadId == main, "unity-await-context");
#if CSASYNC_UPM
        await UpmChecks.RunAsync(main, Check);
#endif
    }
}
