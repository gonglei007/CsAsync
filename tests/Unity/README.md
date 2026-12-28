# Unity compatibility smoke test

Run from the checkout on Windows with PowerShell 7, .NET SDK 9 or later and Unity with Windows Build Support.

```powershell
$unity = 'C:/Unity/6000.7.0f1/Editor/Unity.exe'
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Upm
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Git
./tests/Unity/Invoke-Smoke.ps1 -Unity $unity -Mode Dll
```

The script creates a unique folder below the system temporary directory or the supplied `-WorkRoot`.

| Mode | Input in a fresh project | Checks per host |
|---|---|---|
| `Upm` | Copy the local package to a sibling folder and install via a UPM file dependency. | 21 |
| `Git` | Install the public Git URL pinned to `unity-v0.1.0-preview.1` and report the resolved lock hash. Override with `-Revision` for a candidate. | 21 |
| `Dll` (default) | Build the NuGet package, check for both targets and import only `lib/netstandard2.1/CsAsync.dll`. | 10 |

UPM runs also copy the Getting Started sample script from the checkout into Assets. Run from the matching revision when testing a tag. No GGFramework package or Unity Test Framework dependency is required.

[SmokeEditor.cs](SmokeEditor.cs) creates an empty scene and enters Play Mode after editor startup callbacks. A separate Editor invocation builds the same scene for Windows x64 Mono. [Smoke.cs](Smoke.cs) runs in both hosts. Each host must exit successfully and log the expected number of checks and its platform-specific pass marker. For UPM, the exit check is emitted during shutdown, after the main suite reports its pass marker. A 30-second deadline guards the asynchronous checks. The launcher allows ten minutes per process, including import or build.

| Log | Expected marker |
|---|---|
| `Editor.log` | `CSASYNC PASS WindowsEditor` |
| `Build.log` | `CSASYNC BUILD PASS Windows64 Mono` |
| `Player.log` | `CSASYNC PASS WindowsPlayer` |

## Verified with Unity 6000.7.0f1

Editor Play Mode and the Windows x64 Mono Player run the following ten common checks in batch mode with `-nographics`.

| Check | Behavior |
|---|---|
| `netstandard2.1` or `upm-assemblies` | Verify the DLL target or the separate CsAsync and CsAsync.Unity assemblies. |
| `legacy-retry` | Waterfall retries once, ignores duplicate completion and advances through the legacy TaskCallback overload. |
| `each-and-loops` | Sequential iteration, pre-test and post-test loops finish with the expected value. |
| `timeout` | A missing callback terminates with TimeoutException. |
| `cancel-late-callback` | Cancellation preserves the caller's token. A late success cannot start queued work. |
| `bounded-parallel` | With two callbacks outstanding, the third operation waits for a slot. |
| `ordered-results` | Out-of-order and duplicate callbacks preserve input order and the first result. |
| `result-adapters` | Existing no-value tasks use separate adapters. |
| `fail-fast` | The first failure interrupts a sibling waiting for a missing callback and preserves the original exception. |
| `unity-await-context` | A direct await on the Unity main thread resumes there. Worker delegates and final callbacks have no main-thread guarantee. |

### UPM adapter checks

[UpmChecks.cs](UpmChecks.cs) runs eleven additional checks in each host.

| Checks | Behavior |
|---|---|
| `inline-on-main`, `worker-to-main`, `worker-capture-rejected` | Run inline, post a worker request to Unity and reject creating a scope off the main thread. |
| `step-exception`, `waterfall-step` | Preserve the original exception and update a real GameObject from a Waterfall step. |
| `disable-keeps-lifetime`, `destroy-cancels-owner-only` | Disabling preserves the scope. Destroying the owner cancels a pending callback, isolates a late result and leaves the session running. |
| `caller-cancellation`, `dispose-before-dispatch` | Honor caller cancellation and skip a queued write after disposal. |
| `package-sample` | Run the imported component and check its GameObject name. |
| `play-session-exit` | A session with no object owner or explicit disposal receives cancellation during Play Mode exit or Player shutdown. |

The script retains the generated project, package, executable and logs in the printed folder. Both installation paths target Windows. IL2CPP, mobile builds, WebGL and graphics rendering are outside its scope. The library uses the thread pool and timers.
