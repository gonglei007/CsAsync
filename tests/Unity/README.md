# Unity compatibility smoke test

Run from the checkout on Windows with PowerShell 7, .NET SDK 9 or later and Unity with Windows Build Support.

```powershell
./tests/Unity/Invoke-Smoke.ps1 -Unity 'C:/Unity/6000.7.0f1/Editor/Unity.exe'
```

The script creates a unique folder below the system temporary directory or the supplied `-WorkRoot`. It builds a local NuGet package, checks for both target assemblies and copies only `lib/netstandard2.1/CsAsync.dll` into a new project's `Assets/Plugins`. No source copy, GGFramework package or Unity Test Framework dependency is required.

[SmokeEditor.cs](SmokeEditor.cs) creates an empty scene and enters Play Mode after editor startup callbacks. A separate Editor invocation builds the same scene for Windows x64 Mono. [Smoke.cs](Smoke.cs) runs in both hosts. Each host must exit successfully and log ten checks and its platform-specific pass marker. A 30-second deadline guards the asynchronous checks. The launcher allows ten minutes per process, including import or build.

| Log | Expected marker |
|---|---|
| `Editor.log` | `CSASYNC PASS WindowsEditor` |
| `Build.log` | `CSASYNC BUILD PASS Windows64 Mono` |
| `Player.log` | `CSASYNC PASS WindowsPlayer` |

## Verified with Unity 6000.7.0f1

Editor Play Mode and the Windows x64 Mono Player each passed all ten checks in batch mode with `-nographics`.

| Check | Behavior |
|---|---|
| `netstandard2.1` | The loaded library declares .NET Standard 2.1. |
| `legacy-retry` | Waterfall retries once, ignores duplicate completion and advances through the legacy TaskCallback overload. |
| `each-and-loops` | Sequential iteration, pre-test and post-test loops finish with the expected value. |
| `timeout` | A missing callback terminates with TimeoutException. |
| `cancel-late-callback` | Cancellation preserves the caller's token. A late success cannot start queued work. |
| `bounded-parallel` | With two callbacks outstanding, the third operation waits for a slot. |
| `ordered-results` | Out-of-order and duplicate callbacks preserve input order and the first result. |
| `result-adapters` | Existing no-value tasks use separate adapters. |
| `fail-fast` | The first failure interrupts a sibling waiting for a missing callback and preserves the original exception. |
| `unity-await-context` | A direct await on the Unity main thread resumes there. Worker delegates and final callbacks have no main-thread guarantee. |

The script retains the generated project, package, executable and logs in the printed folder. The test covers a managed DLL on Windows. IL2CPP, mobile builds, WebGL and graphics rendering are outside its scope. The library uses the thread pool and timers.
