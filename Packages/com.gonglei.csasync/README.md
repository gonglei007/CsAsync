# CsAsync for Unity

A standalone Unity 6 package for callback and Task workflows. It includes a Unity-independent `CsAsync` assembly and a `CsAsync.Unity` adapter. No other packages are required.

## Install

In Package Manager choose **Install package from git URL** and paste this pinned URL.

```text
https://github.com/gonglei007/CsAsync.git?path=/Packages/com.gonglei.csasync#unity-v0.1.0-preview.1
```

Remove any previous CsAsync DLL or copied sources first. Projects using custom assembly definitions should reference `CsAsync` and `CsAsync.Unity`. Use the .NET Standard 2.1 API compatibility level.

Import **Getting Started** from the package's Samples tab, attach `CsAsyncExample` to an empty GameObject and enter Play Mode. Its name becomes `CsAsync Score 42`.

## Bind a workflow to a component

```csharp
using System;
using System.Threading.Tasks;
using CsAsync;
using CsAsync.Unity;
using UnityEngine;

public class ScoreView : MonoBehaviour
{
    public async Task RefreshAsync()
    {
        using var flow = UnityFlow.For(this);
        var steps = new Waterfall();
        int value = 0;
        steps.AddTask((Action<Exception> done) =>
        {
            value = 42;
            done(null);
        });
        steps.AddTask(flow.Step(() => gameObject.name = $"Score {value}"));
        try
        {
            await steps.RunAsync(flow.Token);
        }
        catch (OperationCanceledException) when (flow.Token.IsCancellationRequested) { }
    }
}
```

![UnityFlow runs a main-thread call inline and queues a worker call. Cancellation skips a queued action only if it has yet to start.](Documentation~/unity-dispatch.svg)

- Create `UnityFlow.For(owner, ct)` on Unity's main thread during play. It links the optional caller token, [component destruction](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/MonoBehaviour-destroyCancellationToken.html) and [play session exit](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Application-exitCancellationToken.html). Disabling a component leaves its scope alive. Dispose it in `OnDisable` if that is your boundary.
- `UnityFlow.ForPlaySession(ct)` is independent of scene objects. Both factories return disposable scopes. Pass `flow.Token` to `RunAsync` or `Start` so cancellation ends pending callback waits. Dispose after the last step completes.
- From any thread, `await flow.InvokeAsync(() => gameObject.name)` reads a value on the captured main thread. `flow.Step(action)` adapts a synchronous action to `Waterfall.AddTask` or `Parallel.AddTask`. Exceptions propagate to the returned Task or the step callback.
- Main-thread calls run inline. Worker calls are posted to the Unity synchronization context. Only the delegate is dispatched. Existing step bodies and completion callbacks have no main-thread guarantee. Avoid async delegates, blocking waits and accessing Unity objects from worker code.
- Cancellation skips work that has not started. It cannot interrupt an executing delegate or undo external I/O. Keep main-thread actions short and pass cancellation through to underlying work. Timeouts end the wait, so dispose the scope when abandoning a sequence.

## Coverage

The [standalone regression](https://github.com/gonglei007/CsAsync/tree/unity-v0.1.0-preview.1/tests/Unity) targets Unity 6000.7.0f1 Editor Play Mode and Windows x64 Mono. IL2CPP and mobile are unverified. This implementation requires threads and timers. WebGL is outside the preview's scope.
