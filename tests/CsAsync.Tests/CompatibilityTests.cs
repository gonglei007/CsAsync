using System.Reflection;
using System.Runtime.Versioning;

namespace CsAsync.Tests;

public class CompatibilityTests
{
    [Fact]
    public void HostLoadsExpectedLibraryTarget()
    {
        var target = typeof(Waterfall).Assembly.GetCustomAttribute<TargetFrameworkAttribute>();
#if NET8_0
        Assert.Equal(".NETStandard,Version=v2.1", target?.FrameworkName);
#elif NET9_0
        Assert.Equal(".NETCoreApp,Version=v9.0", target?.FrameworkName);
#else
#error Add an explicit library target check for this test host.
#endif
    }

    [Fact]
    public async Task NullGuardsPreserveParameterNames()
    {
        var batch = new Parallel();
        Assert.Equal("callback", Assert.Throws<ArgumentNullException>(() => batch.Start(null!)).ParamName);
        Assert.Equal("task", Assert.Throws<ArgumentNullException>(() => batch.AddTask(null!)).ParamName);
        var missing = await Assert.ThrowsAsync<ArgumentNullException>(() => batch.RunAndCollectAsync<int>(null!));
        Assert.Equal("taskFactory", missing.ParamName);
        missing = await Assert.ThrowsAsync<ArgumentNullException>(() => Parallel.CollectAsync<int>(null!));
        Assert.Equal("tasks", missing.ParamName);
    }

    [Fact]
    public async Task WorkerCancellationKeepsOriginalTokenAndStopsQueue()
    {
        var cancelled = new CancellationToken(true);
        int queued = 0;
        var batch = new Parallel(new ParallelOptions { MaxConcurrency = 1 });
        batch.AddTask(done => done(new OperationCanceledException(cancelled)));
        batch.AddTask(done => { queued++; done(null!); });
        var run = batch.RunAsync();
        var error = await Assert.ThrowsAsync<OperationCanceledException>(
            () => run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(run.IsCanceled);
        Assert.Equal(cancelled, error.CancellationToken);
        Assert.Equal(0, queued);
    }
}
