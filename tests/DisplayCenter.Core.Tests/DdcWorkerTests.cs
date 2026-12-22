using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Tests;

public class DdcWorkerTests
{
    [Fact]
    public async Task Queued_work_with_one_key_coalesces_to_the_latest()
    {
        using var worker = new DdcWorker("test");
        using var release = new ManualResetEventSlim();
        var ran = new List<int>();
        var blocker = worker.RunAsync(_ => release.Wait(TimeSpan.FromSeconds(30)));

        var tasks = Enumerable.Range(1, 30)
            .Select(i => worker.RunAsync(_ => { ran.Add(i); return i; }, "brightness"))
            .ToList();
        release.Set();
        var results = await Task.WhenAll(tasks).Soon();
        await blocker.Soon();

        Assert.Equal([30], ran);
        Assert.All(results, r => Assert.Equal(30, r));
    }

    [Fact]
    public async Task Replaced_work_moves_behind_work_queued_in_between()
    {
        using var worker = new DdcWorker("test");
        using var release = new ManualResetEventSlim();
        var ran = new List<string>();
        _ = worker.RunAsync(_ => release.Wait(TimeSpan.FromSeconds(30)));

        var first = worker.RunAsync(_ => Note("old"), "a");
        var other = worker.RunAsync(_ => Note("mode"), "b");
        var second = worker.RunAsync(_ => Note("new"), "a");
        release.Set();
        await Task.WhenAll(first, other, second).Soon();

        Assert.Equal(["mode", "new"], ran);

        bool Note(string text)
        {
            ran.Add(text);
            return true;
        }
    }

    [Fact]
    public async Task Exceptions_reach_the_caller_and_leave_the_thread_alive()
    {
        using var worker = new DdcWorker("test");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => worker.RunAsync<int>(_ => throw new InvalidOperationException()).Soon());

        Assert.Equal(1, await worker.RunAsync(_ => 1).Soon());
    }

    [Fact]
    public async Task Disposal_runs_queued_work_then_the_exit_action()
    {
        var ran = new List<string>();
        using var release = new ManualResetEventSlim();
        var worker = new DdcWorker("test", TimeSpan.FromSeconds(10), () => ran.Add("exit"));
        _ = worker.RunAsync(_ => release.Wait(TimeSpan.FromSeconds(30)));
        var last = worker.RunAsync(_ => { ran.Add("last write"); return true; });

        var disposing = Task.Run(worker.Dispose);
        release.Set();
        await disposing.Soon();

        Assert.True(await last.Soon());
        Assert.Equal(["last write", "exit"], ran);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => worker.RunAsync(_ => 1));
    }

    [Fact]
    public async Task Disposal_does_not_hang_on_a_stuck_call()
    {
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var worker = new DdcWorker("test", TimeSpan.FromMilliseconds(100));
        var stuck = worker.RunAsync(_ =>
        {
            started.Set();
            return release.Wait(TimeSpan.FromSeconds(60));
        });
        var queued = worker.RunAsync(_ => true);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));

        await Task.Run(worker.Dispose).Soon();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stuck.Soon());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.Soon());
        release.Set();
    }

    [Fact]
    public async Task Disposing_from_the_worker_thread_does_not_deadlock()
    {
        var worker = new DdcWorker("test", TimeSpan.FromSeconds(60));

        Assert.True(await worker.RunAsync(_ => { worker.Dispose(); return true; }).Soon());
    }
}
