using DisplayCenter.Core.Frames;

namespace DisplayCenter.Core.Tests;

/// <summary>The session's life and the permission states, without a real session.</summary>
public sealed class FrameSourceTests : IDisposable
{
    private readonly FakeEtw _etw = new();
    private readonly EtwFrameSource _source;
    private readonly List<FrameSourceStatus> _changes = [];

    public FrameSourceTests()
    {
        _source = new EtwFrameSource(_etw);
        _source.StatusChanged += _changes.Add;
    }

    public void Dispose() => _source.Dispose();

    [Fact]
    public void Starting_enables_only_the_present_events()
    {
        Assert.Equal(new FrameSourceStatus(FrameSourceState.Running), _source.Start());

        Assert.Equal(["start", "enable", "enable", "open"], _etw.Calls);
        Assert.Equal(PresentDecoder.DxgiProvider, _etw.Enabled[0].Provider);
        Assert.Equal([42, 55], _etw.Enabled[0].Ids);
        Assert.Equal(PresentDecoder.Direct3D9Provider, _etw.Enabled[1].Provider);
        Assert.Equal([1], _etw.Enabled[1].Ids);
        Assert.All(_etw.Enabled, e => Assert.Equal(PresentDecoder.Keywords, e.Keywords));
        Assert.Equal(FrameSourceState.Running, _source.Start().State);
        Assert.Equal(4, _etw.Calls.Count);
    }

    [Fact]
    public void Events_arrive_and_the_session_is_flushed()
    {
        var presents = new List<FramePresent>();
        _source.Presented += presents.Add;
        _source.Start();

        _etw.Consumer!.Emit(PresentDecoder.DxgiProvider, 42, 3, 10, 0xA);
        _etw.Consumer!.Emit(PresentDecoder.DxgiProvider, 42, 3, 11, 0xA, flags: 1);

        Assert.Single(presents);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref _etw.Flushes) > 0, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Stopping_and_disposing_end_the_session()
    {
        _source.Start();
        var consumer = _etw.Consumer!;

        _source.Stop();

        Assert.False(_etw.SessionExists);
        Assert.False(_etw.Claimed);
        Assert.True(consumer.Disposed);
        Assert.Equal(FrameSourceState.Stopped, _source.Status.State);

        _source.Start();
        _source.Dispose();

        Assert.False(_etw.SessionExists);
        Assert.Equal(
            [FrameSourceState.Running, FrameSourceState.Stopped, FrameSourceState.Running, FrameSourceState.Stopped],
            _changes.Select(c => c.State));
        Assert.Throws<ObjectDisposedException>(() => _source.Start());
    }

    [Fact]
    public void A_left_over_session_is_stopped_and_started_anew()
    {
        _etw.LeftOver = true;

        Assert.Equal(FrameSourceState.Running, _source.Start().State);

        Assert.Equal(["start", "stop", "start", "enable", "enable", "open"], _etw.Calls);
    }

    [Fact]
    public void A_session_of_a_running_instance_is_left_alone()
    {
        _source.Start();
        _etw.Calls.Clear();
        using var second = new EtwFrameSource(_etw);

        Assert.Equal(new FrameSourceStatus(FrameSourceState.Failed, 183), second.Start());
        second.Stop();

        Assert.Empty(_etw.Calls);
        Assert.True(_etw.SessionExists);
    }

    [Fact]
    public void Denied_access_is_reported_as_no_permission()
    {
        _etw.StartError = 5;

        Assert.Equal(new FrameSourceStatus(FrameSourceState.NoPermission, 5), _source.Start());
        Assert.False(_etw.Claimed);
        Assert.Equal(["start"], _etw.Calls);
    }

    [Theory]
    [InlineData(1450, 0, 0, FrameSourceState.Failed)]
    [InlineData(0, 5, 0, FrameSourceState.NoPermission)]
    [InlineData(0, 87, 0, FrameSourceState.Failed)]
    [InlineData(0, 0, 87, FrameSourceState.Failed)]
    public void A_failed_start_leaves_no_session(int start, int enable, int open, FrameSourceState expected)
    {
        (_etw.StartError, _etw.EnableError, _etw.OpenError) = (start, enable, open);

        var status = _source.Start();

        Assert.Equal(new FrameSourceStatus(expected, start + enable + open), status);
        Assert.False(_etw.SessionExists);
        Assert.False(_etw.Claimed);
    }

    [Fact]
    public void A_session_ended_by_someone_else_is_reported()
    {
        _source.Start();
        var consumer = _etw.Consumer!;

        consumer.End(4201);

        Assert.True(SpinWait.SpinUntil(() => consumer.Disposed, TimeSpan.FromSeconds(10)));
        Assert.Equal(new FrameSourceStatus(FrameSourceState.Failed, 4201), _source.Status);
        Assert.False(_etw.Claimed);
    }

    [Theory]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, true, true, true, false)]
    [InlineData(true, false, false, true, false)]
    public void Permission_states(bool admin, bool enabled, bool listed, bool works, bool signIn)
    {
        var status = FrameAccess.Check(new FakeGroups(admin, enabled, listed));

        Assert.Equal(works, status.ExpectedToWork);
        Assert.Equal(signIn, status.NeedsSignIn);
        Assert.Equal(listed ? GroupMembership.Member : GroupMembership.NotMember, status.AccountMembership);
    }

    [Fact]
    public void An_unreadable_group_is_unknown() =>
        Assert.Equal(GroupMembership.Unknown, FrameAccess.Check(new FakeGroups(false, false, null)).AccountMembership);

    [Fact]
    public void The_real_permission_check_only_reads() => Assert.NotNull(FrameAccess.Check());
}
