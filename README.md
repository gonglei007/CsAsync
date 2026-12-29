# CsAsync

[中文文档](README.zh-CN.md)

C# asynchronous flow control library inspired by Node.js `async`. Provides composable primitives for orchestrating callback-based and Task-based async workflows in a clean, readable manner.

## Why CsAsync?

Nested async callbacks quickly become unreadable — especially in game development where complex sequences of loading, animation, networking, and logic are the norm. CsAsync turns deeply nested "callback hell" into flat, linear, and maintainable code.

![Waterfall runs distinct steps in sequence. Each processes one item at a time. Whilst tests before the first run and DoWhilst tests after it. Parallel can limit concurrency while CollectAsync preserves input order.](docs/images/workflows.svg)

### Game Development Scenarios

| Primitive | Game Use Case |
|---|---|
| `Waterfall` | **Game initialization** — load config → preload assets → init subsystems → show main menu, each step waiting for the previous. **Cutscene sequences** — play dialogue → wait for input → trigger animation → advance story, with a timeout to stop a stalled sequence. |
| `Waterfall` + retry | **Configuration fetch** — bound retries for an idempotent read. |
| `Whilst` | **Turn-based game loop** — continue processing turns while game is not over. **AI patrol** — execute patrol route while enemy is alive. |
| `DoWhilst` | **Loading retry** — attempt to load asset, retry on failure until success or max count. |
| `Each<T>` | **Batch asset loading** — iterate over an asset list, loading each texture/model sequentially with progress reporting. **Entity initialization** — spawn a list of NPCs one by one to avoid frame spikes. |
| `Parallel` | **Concurrent asset preloading** — load textures, audio, and config in parallel with a concurrency cap to control memory/IO. **Multiplayer ready-check** — wait for all players to signal ready simultaneously. |

### General Scenarios

- **API orchestration** — chain multiple backend calls where each depends on the previous.
- **File processing** — process a directory of files sequentially or in parallel batches.
- **UI workflows** — step-by-step wizards, multi-page form submissions.
- **Data pipelines** — ETL operations with per-stage timeout and error recovery.

---

## Installation

The library builds for `netstandard2.1` and `net9.0` with shared callback, cancellation and scheduling logic. It has no Unity or third-party runtime dependency.

| Consumer | Assembly |
|---|---|
| .NET 9 | `lib/net9.0/CsAsync.dll` |
| .NET 8 or another .NET Standard 2.1 host | `lib/netstandard2.1/CsAsync.dll` |
| Unity 6 | Standalone UPM package or core-only `lib/netstandard2.1/CsAsync.dll` |

From a .NET project next to a CsAsync checkout, add a project reference and use `using CsAsync;`. The SDK selects the compatible target.

```bash
dotnet add reference ../CsAsync/src/CsAsync/CsAsync.csproj
```

For released builds, use `dotnet add package CsAsync` after checking that the selected version includes the APIs you need.

## Unity integration

### Unity Package Manager preview

Select **Install package from git URL** in Package Manager and paste the pinned URL. The package includes both the shared workflow sources and the Unity adapter, with no GGFramework dependency. Remove older CsAsync DLLs or copied sources first.

```text
https://github.com/gonglei007/CsAsync.git?path=/Packages/com.gonglei.csasync#unity-v0.1.0-preview.1
```

Reference `CsAsync` and `CsAsync.Unity` from custom assembly definitions. Import **Getting Started** from Samples, attach `CsAsyncExample` to a GameObject and enter Play Mode. Its name changes to `CsAsync Score 42`.

Create the scope on the main thread. Use this inside an async method on a `MonoBehaviour`.

```csharp
using var flow = CsAsync.Unity.UnityFlow.For(this);
var sequence = new CsAsync.Waterfall();
sequence.AddTask(flow.Step(() => gameObject.name = "Ready"));
try
{
    await sequence.RunAsync(flow.Token);
}
catch (System.OperationCanceledException) when (flow.Token.IsCancellationRequested) { }
```

![UnityFlow runs a main-thread call inline and queues a worker call. Cancellation skips a queued action only if it has yet to start.](Packages/com.gonglei.csasync/Documentation~/unity-dispatch.svg)

- `UnityFlow.For(this)` cancels on destruction, play exit, caller cancellation or disposal. Disabling the component keeps the scope alive. Dispose in `OnDisable` for a shorter lifetime.
- `UnityFlow.ForPlaySession()` can span scenes. Both factories accept a caller token. Pass `flow.Token` to `Start` or `RunAsync` to cancel pending callback waits.
- `flow.InvokeAsync(() => gameObject.name)` reads a value on the main thread. Calls run inline there or queue from workers. Cancellation skips pending actions. Only the synchronous delegate is dispatched. Existing step and final callbacks retain their threading behavior.
- See the [package guide](Packages/com.gonglei.csasync/README.md) and [preview release](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1). Unity and NuGet are versioned independently.

### GGFramework Demo

[GGFramework-Demo](https://github.com/gonglei007/GGFramework-Demo) installs `com.gonglei.csasync` directly and [locks it](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Packages/packages-lock.json) to [unity-v0.1.0-preview.1](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1) ([ea1a653](https://github.com/gonglei007/CsAsync/commit/ea1a65365a822fab68c40e3d864da93a4cb1dd8a)). The integration is optional. GGClient owns startup and hands data to the lobby. The [task monitor](#async-task-monitor) shows how the Demo shares its resource budget across batches. The serial startup example uses CsAsync to run initialization tasks in sequence. Removing the package hides the serial startup button and the CsAsync panel. Regular offline and online startup remain available.

1. Open `unity_project` in Unity and choose **GGFramework → Demo → Play Showcase**. Select **Start offline + CsAsync · serial tasks** to run the configuration, validation and summary steps in sequence.
2. In **CsAsync 编排**, select **暂留首批回调**. At **2/4**, switch from Home to Inventory. The old page ignores two late results and skips two queued loads. The new page publishes four results in input order with one main-thread UI update. [Walkthrough](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#csasync-异步编排)

[Demo 70c0c9a on GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52277331504/attempts/2) passed **11/11 desktop stages** on Unity 6000.7.0f1. Editor and Windows Player each passed **97/97** startup and runtime checks, including [all six CsAsync checks](https://github.com/gonglei007/GGFramework-Demo/blob/b2db7749e5cfdebf2f2dcd21a703b910ff81ff77/documents/showcase-verification.md#70c0c9a-远端验收). The Android ARM64 IL2CPP development APK passed build and signature checks. No device tests ran.

#### Async task monitor

Choose **GGFramework → Demo → Play Showcase**, enter the lobby offline or online, then open **[异步任务监控](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#异步任务监控)** (Async task monitor). The monitor works with or without CsAsync.

1. Select **演练并发竞争**. Wait for three batches, then select **放行一项**. The critical scene load gets the next slot ahead of the normal page load. The other background icon reads keep running.
2. Cancel the queued page batch with **取消本批**, then select **全部放行**. The other two batches finish. Start **演练 3 秒超时** and leave delivery paused to see a timeout in the history.

[Demo’s resource budget](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/BatchBudget.cs) shares **4 slots** across lobby preloads, scene switches, pages and shop icons. Each batch has a limit of 1, 2 or 4. Lobby and scene loads have critical priority, the example page has normal priority and shop icons run in the background. Requests of equal priority run in submission order. [LimitedBatch](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/LimitedBatch.cs) uses CsAsync when installed and Unity coroutines otherwise. The default 60-second timeout includes time in the queue and paused delivery. Cancellation drops queued work and ignores late callbacks. A Unity read already in flight keeps its slot until it finishes.

[Demo e34e735 on GitHub Actions, attempt 2](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52512691365/attempts/2) passed **11/11** desktop stages with CsAsync and **6/6** without it. Editor and Windows Player each passed **136/136** startup and runtime checks with CsAsync and **130/130** with coroutines. All four reports passed [15/15 task checks](https://github.com/gonglei007/GGFramework-Demo/blob/ae276be642656d422e6a85f956dfc37b4954e959/documents/showcase-verification.md#e34e735-任务管理断言). Each stress test ran 32 rounds of three batches with five simulated reads each (480 reads). Peak concurrency was 4. No active batches, occupied slots or queued requests remained after any round.

#### Lobby preloading

In **GGFramework → Demo → Play Showcase**, set **Next start · limit** to **2**, enable **Hold after 2**, then choose **Start offline · activate v2** or **Start online · sign in**. At **2/5**, two resources are held, two occupy loading slots and one is queued. Choose **Resume preload** and open **开始体验** in the lobby to inspect the handoff summary. To test cleanup, choose **Cancel** at **2/5**, then **Retry from start**. [Walkthrough and failure controls](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#大厅资源预加载)

The [Demo host](https://github.com/gonglei007/GGFramework-Demo/blob/20627fe603f0b3ea4e7aaec9f2c41bd807a00e57/unity_project/Assets/FrameworkShowcase/LobbyPreload.cs) uses CsAsync to schedule up to 1, 2 or 4 reads. Removing `com.gonglei.csasync` switches preloading to Unity coroutines with the same limits. GGResource Groups holds the runtime copies for each attempt. GGClient releases them on failure or cancellation. Only the current successful attempt can transfer them once to the lobby, which reuses them until the session ends.

[Demo 20627fe on GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/attempts/3) passed **11/11** stages with CsAsync and **6/6** without it. Editor and Windows Player each passed **109/109** startup and runtime checks with the package and **103/103** with coroutines, including [all 12 preload checks](https://github.com/gonglei007/GGFramework-Demo/blob/fe0f5c6d4b35b73b38204223d6f10bdd31d2814f/documents/showcase-verification.md#20627fe-预加载断言) in each run. Only the six checks for the dedicated CsAsync examples require the package.

#### Scene switching and rollback

Choose **GGFramework → Demo → Play Showcase**, start offline or online, then open **客户端运行期** in the lobby. [Scene walkthrough](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#场景资源预加载)

1. Set the limit to **1** and select **进入训练场** (training room), then **模拟切场失败**. The required icon is missing, so the training room stays active.
2. Set the limit to **2**, enable **暂留 2/5**, then select **进入补给站** (supply station). Two items are ready, two still occupy slots and one is queued. Select **取消切换** to cancel.
3. Set the limit to **4**, enable **缺少装饰**, then enter the supply station again. It opens with four assets and no decorative star.

The [shared scheduler](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/unity_project/Assets/FrameworkShowcase/LimitedBatch.cs) uses CsAsync when installed and Unity coroutines otherwise. Both support limits of 1, 2 or 4. The [Demo loader](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.RoomLoad.cs) registers GGResource Groups handles with the candidate scene’s `FlowStage.Context`. GGClient’s ClientFlow commits the prepared scene before retiring the old one. Failure or cancellation releases only the candidate’s handles. Late callbacks cannot change the active scene.

[Demo 4af05c3 on GitHub Actions, attempt 3](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/attempts/3) passed **11/11** desktop stages with CsAsync and **6/6** without it. Editor and Windows Player each passed **121/121** startup and runtime checks with CsAsync and **115/115** with coroutines, including [12/12 scene checks](https://github.com/gonglei007/GGFramework-Demo/blob/2d6d6a3b4024832648b5b905becff62a3ef80b3a/documents/showcase-verification.md#4af05c3-切场断言) in every report.

[Isolated retest of the 7225af4 timing fix](https://github.com/gonglei007/GGFramework-Demo/blob/2d6d6a3b4024832648b5b905becff62a3ef80b3a/documents/showcase-verification.md#7225af4-时序修复独立复测) applied only the change that lets the first batch fill its slots before cached results are delivered in pause mode. Normal transitions have no extra wait. With CsAsync, one Editor run and six consecutive Windows Player runs each passed **121/121**. With coroutines, one Editor run and three consecutive Player runs each passed **115/115**. All 11 local runs passed **12/12** scene checks.

#### Shop icon batches

The [Demo lockfile](https://github.com/gonglei007/GGFramework-Demo/blob/41fa7ffe3a9de27b4f7af95ea73a144423e45221/unity_project/Packages/packages-lock.json) pins the optional Unity package to `unity-v0.1.0-preview.1`. Open **配置 / 商店 → 8 件集市** from the lobby after a regular offline or online start. Choose **并发 2** and then **暂留首批** to hold the first two loads. Six items stay queued. Select **继续交付** to finish or **取消批次** to release the batch. [Try the shop](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/config-shop.md#图标批次)

The cancellation test lets two icons finish before pausing the next pair. Cancelling at that point releases the two loaded copies. Late results cannot update the shop, and the four queued loads never start.

![Shop batch with two loading slots. The first pause holds no icons. After two deliveries, cancelling releases two copies, ignores two late results and skips four queued loads.](docs/images/shop-batch.svg)

CsAsync limits concurrent loads to 1, 2 or 4. GGResource Groups manages the icon handles. Remove `com.gonglei.csasync` and the shop switches to Unity coroutines with the same limits and cleanup rules. [Both paths were tested locally](https://github.com/gonglei007/GGFramework-Demo/blob/41fa7ffe3a9de27b4f7af95ea73a144423e45221/documents/showcase-verification.md#商店图标批次验收).

[Demo 41fa7ff on GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52310390281/attempts/2) ran **with CsAsync installed** and passed **11/11 desktop stages**. Editor passed **269** smoke checks and Windows Player **268**. Both passed [19/19 shop checks, including the 8 new batch checks](https://github.com/gonglei007/GGFramework-Demo/blob/dc030ae60b300d5a7f20805f9f9563d1820c2ea5/documents/showcase-verification.md#41fa7ff-远端验收).

### Core DLL only

1. Run `dotnet pack src/CsAsync -c Release -o bin/packages` at the repository root. Open the generated `.nupkg` as a ZIP.
2. Copy `lib/netstandard2.1/CsAsync.dll` to `Assets/Plugins/`. Select .NET Standard 2.1 for API Compatibility Level. Keep one copy of CsAsync and exclude the other target and library sources.
3. Call and directly `await` from the Unity main thread. Steps run on the thread pool. Access scenes, components and UI after returning to the Unity context. When using `Start`, explicitly dispatch Unity API calls to the main thread.

```csharp
// Inside an async method called on Unity's main thread
int[] values = await CsAsync.Parallel.CollectAsync<int>(
    new System.Action<System.Action<System.Exception, int>>[]
    {
        done => done(null, 42),
        done => done(null, 7)
    }, new CsAsync.ParallelOptions { MaxConcurrency = 2 });
UnityEngine.Debug.Log(values[0]);
```

The .NET examples below use newer C# syntax. Use explicit arrays as above in Unity scripts.

## API Overview

| Class | Description |
|---|---|
| `Waterfall` | Executes tasks sequentially; each task invokes a callback to proceed |
| `Whilst` | Loops while a test condition returns true, executing an async body each iteration |
| `DoWhilst` | Like `Whilst`, but executes the body at least once before testing the condition |
| `Each<T>` | Iterates over a collection, executing an async operation per item sequentially |
| `Parallel` | Executes multiple async tasks concurrently with optional concurrency limiting |

All classes support both **callback-style** (`Start`) and **Task-based** (`RunAsync`) APIs, plus `CancellationToken`.

---

## Completion, cancellation and timeout

- The existing `Action<Exception>` signature accepts `done(null!)` on success and an exception on failure. Each attempt accepts its first completion only. Duplicate or late signals and synchronous throws after completion cannot advance the flow again. The final callback runs once.
- Pre-cancellation skips all steps. Cancellation also ends a wait for a missing callback. `RunAsync` is canceled and `Start` receives an `OperationCanceledException`. Cancellation and timeout end the wait. The caller remains responsible for stopping in-flight I/O and cleaning up side effects.
- Step bodies run on the thread pool. Final callbacks have no main-thread guarantee. Keep predicates, enumeration and result adapters short. Avoid `async void` delegates and pass asynchronous failures to the callback explicitly.
- `Waterfall` consumes its queue. `RemainingCount` excludes the active step. You can run the remaining steps after a failure or cancellation. Overlapping runs on one instance fail with `InvalidOperationException`.
- `TimeoutPerTask` applies separately to each attempt. Use a positive duration, or disable it with `null` or `Timeout.InfiniteTimeSpan`. `MaxRetriesPerTask` counts extra attempts (default 0). Cancellation and timeout are terminal. Only retry ordinary failures of operations safe to repeat. Avoid replaying logins or payments.

## Waterfall

Executes tasks sequentially. Each task must invoke its callback to proceed to the next. Stops on the first error by default.

### Task-based API (recommended)

```csharp
var waterfall = new Waterfall();

waterfall.AddTask(cb =>
{
    Console.WriteLine("1");
    cb(null!);
});

waterfall.AddTask(cb =>
{
    Console.WriteLine("2");
    cb(null!);
});

await waterfall.RunAsync();
```

### With Timeout and Retry

```csharp
var options = new WaterfallOptions
{
    TimeoutPerTask = TimeSpan.FromSeconds(30),
    MaxRetriesPerTask = 2
};

var waterfall = new Waterfall(options);
int attempts = 0;
waterfall.AddTask(cb =>
{
    cb(++attempts == 1 ? new IOException() : null!);
});

using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(1));
await waterfall.RunAsync(cts.Token);
```

### Callback-style API

```csharp
var waterfall = new Waterfall();
waterfall.AddTask(cb => { /* task 1 */ cb(null!); });
waterfall.AddTask(cb => { /* task 2 */ cb(null!); });

waterfall.Start(ex =>
{
    if (ex != null)
        Console.WriteLine($"Failed: {ex.Message}");
    else
        Console.WriteLine("All done!");
});
```

---

## Whilst

Loops while a condition is true, re-evaluating before each iteration.

```csharp
int count = 0;
var whilst = new Whilst(
    test: () => count < 5,
    fn: cb =>
    {
        Console.WriteLine($"Iteration {count}");
        count++;
        cb(null!);
    });

await whilst.RunAsync();
```

---

## DoWhilst

Like `Whilst`, but executes the body at least once before evaluating the condition.

```csharp
int count = 0;
var doWhilst = new DoWhilst(
    test: () => count < 3,
    fn: cb =>
    {
        Console.WriteLine($"Count: {count}");
        count++;
        cb(null!);
    });

await doWhilst.RunAsync();
```

---

## Each\<T\>

Iterates over a collection sequentially, stopping on the first error.

```csharp
var items = new[] { "a", "b", "c" };
var each = new Each<string>(items, (item, cb) =>
{
    Console.WriteLine($"Processing: {item}");
    cb(null!);
});

await each.RunAsync();
```

With cancellation:

```csharp
using var cts = new CancellationTokenSource();
var each = new Each<int>(Enumerable.Range(1, 100), (item, cb) =>
{
    if (item > 10) cts.Cancel();
    cb(null!);
});

await each.RunAsync(cts.Token); // throws OperationCanceledException
```

---

## Parallel

Each run snapshots the task list. Later additions apply to subsequent runs. `MaxConcurrency` is a per-run limit on pending callbacks. Zero means unlimited and negative values are invalid. `Start` returns without waiting for a slot. The first failure stops further scheduling and releases waits for outstanding callbacks.

```csharp
var options = new CsAsync.ParallelOptions { MaxConcurrency = 2 };
var batch = new CsAsync.Parallel(options);
foreach (var item in new[] { "textures", "audio", "config" })
    batch.AddTask(done => { Console.WriteLine(item); done(null!); });

await batch.RunAsync();
```

### Results in input order

Use `CollectAsync<T>` for tasks that return values directly. The callback takes an error followed by a value. Results follow input order even if completion order differs. Empty input returns an empty array. Errors and cancellation never return partial results.

```csharp
var results = await CsAsync.Parallel.CollectAsync<int>([
    done => done(null, 42),
    done => done(null, 7)
], new CsAsync.ParallelOptions { MaxConcurrency = 2 });
// [42, 7]
```

For existing no-value tasks, `RunAndCollectAsync<T>` creates one adapter per task in registration order. On success the adapter receives `null` and must call `publish` before returning. The first published value wins. Missing values or null adapters raise `InvalidOperationException`. Task errors bypass adapters.

```csharp
var batch = new CsAsync.Parallel();
var counts = new int[2];
batch.AddTask(done => { counts[0] = 10; done(null!); });
batch.AddTask(done => { counts[1] = 20; done(null!); });
int next = 0;
var results = await batch.RunAndCollectAsync<int>(publish =>
{
    int index = next++;
    return _ => publish(counts[index]);
});
// [10, 20]
```

## Compatibility and verification

`Waterfall.AddTask(Action<TaskCallback>)` and `DoCallback(null)` remain available. The legacy three-argument constructors for `Whilst` and non-generic `Each` start immediately. Avoid calling `Start` again. Prefer `Each<T>` and explicit `Start(callback, ct)` or `RunAsync(ct)` for new code.

Use .NET SDK 9 or later with the .NET 8 and .NET 9 runtimes installed. Run the suite from the repository root. Each test host checks which assembly it loaded to verify coverage of both targets.

```bash
dotnet test CsAsync.sln -c Release -warnaserror
```

On Windows, run the standalone checks with PowerShell 7 and a Unity Editor with Windows Build Support. Substitute your editor path below.

```powershell
$unity = 'C:/Unity/6000.7.0f1/Editor/Unity.exe'
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Upm
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Git
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Dll
```

Each run creates an empty project, selects the local UPM package, Git tag or NuGet DLL, runs Editor Play Mode, builds and launches the Windows x64 Mono Player. The project and `Editor.log`, `Build.log` and `Player.log` remain under the temporary directory. Use `-WorkRoot` to choose a parent directory. See [verification coverage](https://github.com/gonglei007/CsAsync/blob/master/tests/Unity/README.md).

## License

MIT
