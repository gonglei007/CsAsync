# CsAsync

[English](README.md)

受 Node.js `async` 启发的 C# 异步流程控制库。提供可组合的原语，以清晰、可读的方式编排回调和 Task-based 异步工作流。

## 为什么选择 CsAsync？

嵌套异步回调很快就会变得难以阅读——尤其是在游戏开发中，复杂的加载、动画、网络和逻辑序列是常态。CsAsync 将深层嵌套的"回调地狱"转变为扁平、线性、可维护的代码。

![Waterfall 串行执行不同步骤，Each 逐项处理集合，Whilst 先判断，DoWhilst 先执行，Parallel 可限制并发，CollectAsync 按输入顺序返回结果。](docs/images/workflows.zh-CN.svg)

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

当前源码同时构建 `netstandard2.1` 和 `net9.0`，两个目标共用回调、取消和并发调度实现。运行库不依赖 Unity 或第三方包。

| 使用环境 | 选择的程序集 |
|---|---|
| .NET 9 | `lib/net9.0/CsAsync.dll` |
| .NET 8 或其他兼容 .NET Standard 2.1 的宿主 | `lib/netstandard2.1/CsAsync.dll` |
| Unity 6 | 独立 UPM 包，或仅使用核心 DLL `lib/netstandard2.1/CsAsync.dll` |

在 .NET 项目中引用相邻的源码仓库，SDK 会选择兼容的目标。在代码中添加 `using CsAsync;`。

```bash
dotnet add reference ../CsAsync/src/CsAsync/CsAsync.csproj
```

使用 NuGet 发行版时可运行 `dotnet add package CsAsync`，请先核对所选版本包含需要的接口。

## Unity 接入

### Unity Package Manager 预览包

在 Package Manager 中选择 **Install package from git URL**，粘贴以下固定版本地址。此包独立于 GGFramework，内含核心源码和 Unity 适配器。先移除工程内旧的 CsAsync DLL 或源码副本。

```text
https://github.com/gonglei007/CsAsync.git?path=/Packages/com.gonglei.csasync#unity-v0.1.0-preview.1
```

使用自定义 asmdef 的脚本需要引用 `CsAsync` 和 `CsAsync.Unity`。在 Samples 中导入 **Getting Started**，将 `CsAsyncExample` 挂到空物体，运行后物体名变为 `CsAsync Score 42`。

在主线程上创建作用域。下面的代码可放进 `MonoBehaviour` 的异步方法中。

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

![UnityFlow 在主线程直接执行委托，工作线程调用则排队。取消时跳过尚未开始的委托，已开始的委托继续执行。](docs/images/unity-dispatch.zh-CN.svg)

- `UnityFlow.For(this)` 随组件销毁、退出运行、外部令牌取消或主动释放而取消。停用组件仍保留作用域。需要随停用取消时，在 `OnDisable` 释放它。
- `UnityFlow.ForPlaySession()` 适用于跨场景工作。两种作用域都支持传入调用方令牌。把 `flow.Token` 传入 `Start` 或 `RunAsync` 才能结束等待中的旧回调。
- `flow.InvokeAsync(() => gameObject.name)` 在主线程读取值。主线程调用同步执行，工作线程调用排队执行，取消后尚未开始的动作会跳过。调度只覆盖传入的同步委托，原有任务和最终回调的线程约定不变。
- 详见[包内说明](Packages/com.gonglei.csasync/README.md)和[预览版发布记录](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1)。Unity 与 NuGet 分开版本管理。

### GGFramework Demo

[GGFramework-Demo](https://github.com/gonglei007/GGFramework-Demo) 直接安装 `com.gonglei.csasync`，[锁文件](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Packages/packages-lock.json)固定到 [unity-v0.1.0-preview.1](https://github.com/gonglei007/CsAsync/releases/tag/unity-v0.1.0-preview.1)（[ea1a653](https://github.com/gonglei007/CsAsync/commit/ea1a65365a822fab68c40e3d864da93a4cb1dd8a)）。这项集成可选。GGClient 负责启动流程和大厅交接，专用启动示例用 CsAsync 串行执行初始化任务。[异步任务监控](#异步任务监控)展示 Demo 如何在批次间分配资源读取名额。移除包后，串行启动按钮和 CsAsync 编排面板自动隐藏，常规离线和联机入口仍可用。

1. 在 Unity 中打开 `unity_project`，选择 **GGFramework → Demo → Play Showcase**。点击 **Start offline + CsAsync · serial tasks**，依次读取配置、校验初始金币、生成大厅摘要。
2. 在 **CsAsync 编排** 面板点击 **暂留首批回调**，等到 **2/4** 再从主页切到背包。旧页忽略 2 个迟到结果，另 2 项不再启动。新页按输入顺序交付 4 项结果，只在主线程更新一次 UI。[体验步骤](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#csasync-异步编排)

[Demo 70c0c9a 的 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52277331504/attempts/2) 在 Unity 6000.7.0f1 上通过 **11/11 个桌面阶段**。Editor 和 Windows Player 启动与运行期各 **97/97**，其中 [CsAsync 各 6/6](https://github.com/gonglei007/GGFramework-Demo/blob/b2db7749e5cfdebf2f2dcd21a703b910ff81ff77/documents/showcase-verification.md#70c0c9a-远端验收)。Android ARM64 IL2CPP 开发包构建和签名检查通过，未运行真机。

#### 异步任务监控

选择 **GGFramework → Demo → Play Showcase**，离线或联机进入大厅，打开 **[异步任务监控](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#异步任务监控)**。移除 CsAsync 后仍可使用这个面板。

1. 点 **演练并发竞争**，等三个批次都出现后点 **放行一项**。关键切场先于普通页面获得空位，其他后台图标读取继续执行。
2. 在排队的页面批次上点 **取消本批**，再点 **全部放行**，观察其余两批完成。另点 **演练 3 秒超时**，保持暂留，在历史记录中查看超时结果。

[Demo 的资源预算](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/BatchBudget.cs)让大厅预加载、切场、页面和商店图标共享 **4 个名额**，每批上限可为 1、2 或 4。大厅预加载和切场优先级为关键，示例页面为普通，商店图标为后台。同级按申请顺序执行。[LimitedBatch](https://github.com/gonglei007/GGFramework-Demo/blob/e34e735d4865d585f87482974d6fd1e5d5986435/unity_project/Assets/FrameworkShowcase/LimitedBatch.cs) 有包时调用 CsAsync，无包时回退到 Unity 协程。默认 60 秒超时包含排队和暂留时间。取消会撤销排队项并忽略迟到回调，已发出的 Unity 读取结束后才归还名额。

[Demo e34e735 的 GitHub Actions 第 2 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52512691365/attempts/2)带包通过 **11/11** 个桌面阶段，无包通过 **6/6**。Editor 和 Windows Player 的启动与运行期带包各 **136/136**，协程各 **130/130**。四份报告的[任务管理断言](https://github.com/gonglei007/GGFramework-Demo/blob/ae276be642656d422e6a85f956dfc37b4954e959/documents/showcase-verification.md#e34e735-任务管理断言)均为 **15/15**。每次压力测试执行 32 轮，每轮 3 批、每批 5 项，共 480 次模拟读取。全局并发峰值为 4，每轮结束时活动批次、占用和等待均归零。

#### 大厅资源预加载

选择 **GGFramework → Demo → Play Showcase**，把 **Next start · limit** 设为 **2**，勾选 **Hold after 2**，再点 **Start offline · activate v2** 或 **Start online · sign in**。进度停在 **2/5** 时，已持有 2 项，加载中 2 项，排队 1 项。点 **Resume preload** 进入大厅，在「开始体验」查看交接摘要。要观察取消清理，在 **2/5** 时点 **Cancel**，再点 **Retry from start**。[体验步骤与故障模拟](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#大厅资源预加载)

[Demo 宿主](https://github.com/gonglei007/GGFramework-Demo/blob/20627fe603f0b3ea4e7aaec9f2c41bd807a00e57/unity_project/Assets/FrameworkShowcase/LobbyPreload.cs)用 CsAsync 限制并发读取数，移除 `com.gonglei.csasync` 后自动切换到 Unity 协程，两条路径都可选 1、2、4 档。每次启动由 GGResource Groups 独立持有运行时副本。失败或取消时 GGClient 释放本次资源。只有当前尝试成功后，大厅才能领取一次交接，复用资源直到会话结束。

[Demo 20627fe 的 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52442267715/attempts/3)带包通过 **11/11** 个阶段，无包通过 **6/6** 个阶段。Editor 和 Windows Player 的启动与运行期检查带包各 **109/109**，协程各 **103/103**，四份报告均含[预加载 12/12](https://github.com/gonglei007/GGFramework-Demo/blob/fe0f5c6d4b35b73b38204223d6f10bdd31d2814f/documents/showcase-verification.md#20627fe-预加载断言)。相差的 6 项只验证 CsAsync 专用示例。

#### 场景切换与回滚

选择 **GGFramework → Demo → Play Showcase**，离线或联机进入大厅，打开 **客户端运行期**。[切场体验步骤](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/client-startup-showcase.md#场景资源预加载)

1. 选并发 **1**，点 **进入训练场**，再点 **模拟切场失败**。候选场景缺少必要图标，训练场仍可用。
2. 选并发 **2**，勾选 **暂留 2/5**，点 **进入补给站**。此时已交付 2 项、加载中 2 项、排队 1 项。点 **取消切换**，保留训练场。
3. 改选并发 **4**，勾选 **缺少装饰**，再进补给站。星标缺失时仍能交接其余 4 项资源。

[共享调度层](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/unity_project/Assets/FrameworkShowcase/LimitedBatch.cs)优先使用 CsAsync，移除包后自动改用 Unity 协程，两条路径都支持并发 1、2、4。[Demo 加载器](https://github.com/gonglei007/GGFramework-Demo/blob/4af05c33f7fc07c2c1237366a93ed3c8f72487b9/unity_project/Assets/FrameworkShowcase/FrameworkShowcase.RoomLoad.cs)将 GGResource Groups 句柄登记到候选场景的 `FlowStage.Context`。GGClient 的 ClientFlow 提交新场景后才释放旧场景。失败或取消只归还候选句柄，迟到回调无法改写当前场景。

[Demo 4af05c3 的 GitHub Actions 第 3 次运行](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52465221726/attempts/3)带包通过 **11/11** 个桌面阶段，无包通过 **6/6**。Editor 和 Windows Player 的启动与运行期检查带包各 **121/121**，协程各 **115/115**，四份报告均含[切场 12/12](https://github.com/gonglei007/GGFramework-Demo/blob/2d6d6a3b4024832648b5b905becff62a3ef80b3a/documents/showcase-verification.md#4af05c3-切场断言)。

[7225af4 时序修复独立复测](https://github.com/gonglei007/GGFramework-Demo/blob/2d6d6a3b4024832648b5b905becff62a3ef80b3a/documents/showcase-verification.md#7225af4-时序修复独立复测)只引入切场修复。启用暂留时，首批任务占满并发名额后才交付缓存结果，正常切场没有新增等待。带包 Editor 1 轮、Windows Player 连续 6 轮，每轮 **121/121**。协程 Editor 1 轮、Windows Player 连续 3 轮，每轮 **115/115**。本地 11 轮切场均为 **12/12**。

#### 商店图标批次

[Demo 锁文件](https://github.com/gonglei007/GGFramework-Demo/blob/41fa7ffe3a9de27b4f7af95ea73a144423e45221/unity_project/Packages/packages-lock.json)将可选包固定到 `unity-v0.1.0-preview.1`。从普通离线或联机入口进入大厅，选择 **配置 / 商店 → 8 件集市**。点击 **并发 2 → 暂留首批**，可看到 2 项加载中、6 项排队。点击 **继续交付** 完成加载，或点击 **取消批次** 释放资源。[商店体验步骤](https://github.com/gonglei007/GGFramework-Demo/blob/main/documents/config-shop.md#图标批次)

取消测试会先让两个图标交付，再暂留接下来的两个。此时取消批次，商店会释放已加载的两份副本，忽略两个迟到结果，剩下四项不再启动。

![商店图标并发上限为 2。暂留首批时持有 0 项，部分交付后取消时释放 2 项、忽略 2 项、停止排队 4 项。](docs/images/shop-batch.zh-CN.svg)

CsAsync 将并发上限设为 1、2 或 4，GGResource Groups 管理图标句柄。移除 `com.gonglei.csasync` 后商店仍可用，自动改用 Unity 协程，沿用相同的并发上限和清理规则。[两条路径均已通过本地验证](https://github.com/gonglei007/GGFramework-Demo/blob/41fa7ffe3a9de27b4f7af95ea73a144423e45221/documents/showcase-verification.md#商店图标批次验收)。

[Demo 41fa7ff 的 GitHub Actions](https://github.com/gonglei007/GGFramework-Demo/actions/runs/52310390281/attempts/2) 使用**已安装 CsAsync** 的工程，通过 **11/11 个桌面阶段**。Editor 冒烟通过 **269** 项，Windows Player 通过 **268** 项。两端[商店各 19/19，其中新增批次检查各 8/8](https://github.com/gonglei007/GGFramework-Demo/blob/dc030ae60b300d5a7f20805f9f9563d1820c2ea5/documents/showcase-verification.md#41fa7ff-远端验收)。

### 仅使用核心 DLL

1. 在仓库根目录运行 `dotnet pack src/CsAsync -c Release -o bin/packages`。将生成的 `.nupkg` 作为 ZIP 打开。
2. 将 `lib/netstandard2.1/CsAsync.dll` 复制到 Unity 工程的 `Assets/Plugins/`。API Compatibility Level 选择 .NET Standard 2.1。只保留一份 CsAsync，不要同时导入另一个目标或源码。
3. 从 Unity 主线程调用并直接 `await`。步骤在线程池运行，将访问场景、组件和 UI 的操作放在回到 Unity 上下文后执行。使用 `Start` 时请主动把需要 Unity API 的工作派发回主线程。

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

下文的 .NET 示例使用较新的 C# 语法。Unity 脚本可使用上面的显式数组写法。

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

使用 .NET 9 或更新的 SDK，并安装 .NET 8 和 .NET 9 运行时。在仓库根目录执行测试。两组测试会检查实际加载的程序集目标，分别覆盖 Standard 2.1 和 .NET 9。

```bash
dotnet test CsAsync.sln -c Release -warnaserror
```

在 Windows 上通过 PowerShell 7 和安装了 Windows Build Support 的 Unity Editor 运行独立验证。替换下面的编辑器路径。

```powershell
$unity = 'C:/Unity/6000.7.0f1/Editor/Unity.exe'
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Upm
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Git
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Dll
```

脚本每次新建空工程，分别从本地 UPM、公开 Git 标签或本地 NuGet DLL 接入，执行 Editor Play Mode、构建并运行 Windows x64 Mono Player。默认在临时目录保留工程及 `Editor.log`、`Build.log` 和 `Player.log`，可用 `-WorkRoot` 指定父目录。详见[验证范围](https://github.com/gonglei007/CsAsync/blob/master/tests/Unity/README.md)。

## 参考

受 Node.js `async` 库启发。

## 交流讨论

技术交流 QQ 群：242500383

## License

MIT
