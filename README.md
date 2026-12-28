# CsAsync

[中文文档](README.zh-CN.md)

C# asynchronous flow control library inspired by Node.js `async`. Provides composable primitives for orchestrating callback-based and Task-based async workflows in a clean, readable manner.

## Why CsAsync?

Nested async callbacks quickly become unreadable — especially in game development where complex sequences of loading, animation, networking, and logic are the norm. CsAsync turns deeply nested "callback hell" into flat, linear, and maintainable code.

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

This source tree targets `net9.0`. From a .NET 9 project, reference the checkout and add `using CsAsync;`. The examples use the API in this repository.

```bash
dotnet add reference ../CsAsync/src/CsAsync/CsAsync.csproj
```

For released builds, use `dotnet add package CsAsync` after checking that the selected version includes the APIs you need.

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

Run the regression suite from the repository root.

```bash
dotnet test CsAsync.sln -c Release
```

## License

MIT
