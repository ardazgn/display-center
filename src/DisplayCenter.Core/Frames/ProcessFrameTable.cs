namespace DisplayCenter.Core.Frames;

/// <summary>
/// Statistics kept apart per process and swap chain. A process with several swap chains is measured by the
/// one that presented most often in the last second, never by their sum.
/// The number of processes and swap chains kept is bounded; the longest silent one makes room.
/// Thread safe.
/// </summary>
public sealed class ProcessFrameTable(long ticksPerSecond)
{
    public const int MaximumProcesses = 32;
    public const int MaximumSwapChains = 8;

    private readonly Lock _gate = new();
    private readonly Dictionary<int, List<Chain>> _processes = [];

    internal int ProcessCount
    {
        get
        {
            lock (_gate)
            {
                return _processes.Count;
            }
        }
    }

    /// <summary>Records a present. Allocates only for a process or swap chain not seen before.</summary>
    public void Add(in FramePresent present)
    {
        lock (_gate)
        {
            if (!_processes.TryGetValue(present.ProcessId, out var chains))
            {
                if (_processes.Count >= MaximumProcesses)
                {
                    RemoveQuietestProcess();
                }

                _processes[present.ProcessId] = chains = [];
            }

            foreach (var chain in chains)
            {
                if (chain.Address == present.SwapChain && chain.Api == present.Api)
                {
                    chain.Frames.Add(present.Timestamp);
                    return;
                }
            }

            if (chains.Count >= MaximumSwapChains)
            {
                var quietest = chains[0];
                foreach (var chain in chains)
                {
                    if (chain.Frames.Newest < quietest.Frames.Newest)
                    {
                        quietest = chain;
                    }
                }

                chains.Remove(quietest);
            }

            var added = new Chain(present.SwapChain, present.Api, new FrameStatistics(ticksPerSecond));
            added.Frames.Add(present.Timestamp);
            chains.Add(added);
        }
    }

    public FrameSnapshot Snapshot(int processId, long now)
    {
        lock (_gate)
        {
            if (!_processes.TryGetValue(processId, out var chains))
            {
                return FrameSnapshot.NoData;
            }

            long newest = long.MinValue;
            foreach (var chain in chains)
            {
                newest = Math.Max(newest, chain.Frames.Newest ?? long.MinValue);
            }

            long windowStart = newest - FrameStatistics.ToTicks(FrameStatistics.ShortWindow, ticksPerSecond);
            FrameStatistics? busiest = null;
            int most = 0;
            foreach (var chain in chains)
            {
                int count = chain.Frames.CountAfter(windowStart);
                if (count > most)
                {
                    (most, busiest) = (count, chain.Frames);
                }
            }

            return busiest?.Snapshot(now) ?? FrameSnapshot.NoData;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _processes.Clear();
        }
    }

    private void RemoveQuietestProcess()
    {
        int quietest = 0;
        long oldest = long.MaxValue;
        foreach (var (processId, chains) in _processes)
        {
            long newest = long.MinValue;
            foreach (var chain in chains)
            {
                newest = Math.Max(newest, chain.Frames.Newest ?? long.MinValue);
            }

            if (newest < oldest)
            {
                (quietest, oldest) = (processId, newest);
            }
        }

        _processes.Remove(quietest);
    }

    private sealed record Chain(ulong Address, FrameApi Api, FrameStatistics Frames);
}
