# CsAsync

[English](README.md)

受 Node.js `async` 启发的 C# 异步流程控制库。提供可组合的原语，以清晰、可读的方式编排回调和 Task-based 异步工作流。

## 为什么选择 CsAsync？

嵌套异步回调很快就会变得难以阅读——尤其是在游戏开发中，复杂的加载、动画、网络和逻辑序列是常态。CsAsync 将深层嵌套的"回调地狱"转变为扁平、线性、可维护的代码。

### 游戏开发场景

| 原语 | 游戏用例 |
|---|---|
| `Waterfall` | **游戏初始化** — 加载配置 → 预加载资源 → 初始化子系统 → 显示主菜单，每一步等待上一步完成。**过场动画序列** — 播放对话 → 等待输入 → 触发动画 → 推进剧情，超时后停止序列。 |
| `Waterfall` + 重试 | **配置读取** — 对可安全重复的读取设置重试上限。 |
| `Whilst` | **回合制游戏循环** — 游戏未结束时持续处理回合。**AI 巡逻** — 敌人存活时循环执行巡逻路线。 |
| `DoWhilst` | **加载重试** — 尝试加载资源，失败重试直到成功或达到上限。 |
| `Each<T>` | **批量资源加载** — 遍历资源列表，逐个加载贴图/模型并报告进度。**实体初始化** — 逐个生成 NPC 列表以避免帧率波动。 |
| `Parallel` | **并发资源预加载** — 并行加载贴图、音频、配置，通过并发上限控制内存/IO。**多人准备检查** — 同时等待所有玩家发出就绪信号。 |

### 通用场景

- **API 编排** — 串联多个依赖前序结果的后端接口调用。
- **文件处理** — 顺序或并行批量处理目录中的文件。
- **UI 工作流** — 分步向导、多页表单提交。
- **数据管道** — ETL 操作，支持每阶段超时和错误恢复。

---

## 安装

当前源码面向 `net9.0`。从你的 .NET 9 项目目录引用本地源码，在代码中添加 `using CsAsync;`。以下示例使用当前仓库的 API。

```bash
dotnet add reference ../CsAsync/src/CsAsync/CsAsync.csproj
```

使用 NuGet 发行版时可运行 `dotnet add package CsAsync`，请先核对所选版本包含需要的接口。

## API 概览

| 类 | 描述 |
|---|---|
| `Waterfall` | 顺序执行任务，每个任务调用 callback 进入下一个 |
| `Whilst` | 条件为真时循环执行异步任务，每次迭代前重新评估条件 |
| `DoWhilst` | 类似 `Whilst`，但至少执行一次后再测试条件 |
| `Each<T>` | 遍历集合，对每个元素顺序执行异步操作 |
| `Parallel` | 并发执行多个异步任务，支持并发数限制 |

所有类均支持 **回调式 API**（`Start`）和 **Task-based API**（`RunAsync`），以及 `CancellationToken` 取消。

---

## 回调、取消与超时

- 旧签名 `Action<Exception>` 保留。成功调用 `done(null!)`，失败传入异常。每次尝试只接受第一个完成信号，重复、迟到回调及完成后的同步抛错均不会推进流程。最终回调只调用一次。
- 预取消不会启动任务。等待回调期间取消，即使任务一直不回调也能结束。`RunAsync` 返回取消状态，`Start` 收到 `OperationCanceledException`。取消和超时只结束等待，已经发出的 I/O 或副作用需要业务代码自行取消或清理。
- 任务体在线程池执行，最终回调没有主线程保证。条件、枚举和结果适配器应快速返回。避免把 `async void` 直接传给任务，异步错误要显式传回回调。
- `Waterfall` 逐项出队，`RemainingCount` 只统计尚未取出的步骤。失败或取消后可再次运行剩余队列。同一实例同时运行会报 `InvalidOperationException`。
- `TimeoutPerTask` 每次尝试独立计时，使用正时长，`null` 或 `Timeout.InfiniteTimeSpan` 关闭超时。`MaxRetriesPerTask` 是首次尝试以外的次数，默认 0。超时与取消直接终止，普通失败才重试。只对可安全重复的步骤启用重试，避免自动重放登录或支付。

## Waterfall

顺序执行任务。每个任务必须调用回调才会进入下一个任务。默认遇到首个错误时终止。

### Task-based API（推荐）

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

### 带超时与重试

```csharp
var options = new WaterfallOptions
{
    TimeoutPerTask = TimeSpan.FromSeconds(30),  // 单任务超时
    MaxRetriesPerTask = 2                        // 单任务最大重试次数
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

### 回调式 API

```csharp
var waterfall = new Waterfall();
waterfall.AddTask(cb => { /* 任务 1 */ cb(null!); });
waterfall.AddTask(cb => { /* 任务 2 */ cb(null!); });

waterfall.Start(ex =>
{
    if (ex != null)
        Console.WriteLine($"失败: {ex.Message}");
    else
        Console.WriteLine("全部完成!");
});
```

---

## Whilst

当条件为真时循环执行，每次迭代前重新评估条件。

```csharp
int count = 0;
var whilst = new Whilst(
    test: () => count < 5,
    fn: cb =>
    {
        Console.WriteLine($"第 {count} 次迭代");
        count++;
        cb(null!);
    });

await whilst.RunAsync();
```

---

## DoWhilst

类似 `Whilst`，但至少执行一次后再评估条件。

```csharp
int count = 0;
var doWhilst = new DoWhilst(
    test: () => count < 3,
    fn: cb =>
    {
        Console.WriteLine($"计数: {count}");
        count++;
        cb(null!);
    });

await doWhilst.RunAsync();
```

---

## Each\<T\>

顺序遍历集合，遇到第一个错误时终止。

```csharp
var items = new[] { "a", "b", "c" };
var each = new Each<string>(items, (item, cb) =>
{
    Console.WriteLine($"处理: {item}");
    cb(null!);
});

await each.RunAsync();
```

带取消支持：

```csharp
using var cts = new CancellationTokenSource();
var each = new Each<int>(Enumerable.Range(1, 100), (item, cb) =>
{
    if (item > 10) cts.Cancel();
    cb(null!);
});

await each.RunAsync(cts.Token); // 抛出 OperationCanceledException
```

---

## Parallel

每次运行使用独立的任务快照，执行期间新增的任务在下次运行时生效。`MaxConcurrency` 为 0 时不限并发，正数限制每次运行中等待回调的任务数，负数无效。`Start` 不会等待空位。首个错误会停止分配新任务并结束其他回调的等待。

```csharp
var options = new CsAsync.ParallelOptions { MaxConcurrency = 2 };
var batch = new CsAsync.Parallel(options);
foreach (var item in new[] { "textures", "audio", "config" })
    batch.AddTask(done => { Console.WriteLine(item); done(null!); });

await batch.RunAsync();
```

### 按输入顺序收集结果

任务直接产生值时使用 `CollectAsync<T>`。回调参数依次是错误和值，即使乱序完成也按输入顺序返回。空输入得到空数组，失败或取消时不返回部分结果。

```csharp
var results = await CsAsync.Parallel.CollectAsync<int>([
    done => done(null, 42),
    done => done(null, 7)
], new CsAsync.ParallelOptions { MaxConcurrency = 2 });
// [42, 7]
```

已有无返回值任务可继续使用 `RunAndCollectAsync<T>`。工厂按注册顺序为每项创建一个适配器。任务成功后适配器收到 `null`，应在返回前调用 `publish`，首次发布生效。未发布或返回空适配器会触发 `InvalidOperationException`。任务失败会直接传播异常。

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

## 旧接口与验证

`Waterfall.AddTask(Action<TaskCallback>)` 和 `DoCallback(null)` 仍可使用。旧版三参数 `Whilst` 和非泛型 `Each` 构造时自动启动，避免再次调用 `Start`。新代码推荐 `Each<T>` 和显式 `Start(callback, ct)` 或 `RunAsync(ct)`。

在仓库根目录执行回归测试。

```bash
dotnet test CsAsync.sln -c Release
```

## 参考

受 Node.js `async` 库启发。

## 交流讨论

技术交流 QQ 群：242500383

## License

MIT
