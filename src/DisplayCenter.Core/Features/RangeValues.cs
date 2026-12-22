namespace DisplayCenter.Core.Features;

/// <summary>Limits of a range feature: the reported maximum, narrowed by the values the monitor lists.</summary>
public static class RangeValues
{
    /// <summary>
    /// The listed values that do not exceed the reported maximum. Empty if there is no list, or if none of it
    /// is within the maximum, in which case the list is not believed.
    /// </summary>
    public static IReadOnlyList<uint> Usable(IReadOnlyList<uint> allowed, uint maximum)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        return allowed.Count == 0 || allowed[^1] <= maximum ? allowed : [.. allowed.Where(v => v <= maximum)];
    }

    /// <summary>The highest value that may be written.</summary>
    public static uint EffectiveMaximum(IReadOnlyList<uint> allowed, uint maximum) =>
        Usable(allowed, maximum) is { Count: > 0 } usable ? usable[^1] : maximum;

    /// <summary>
    /// The writable value closest to <paramref name="value"/>. Halfway between two listed values goes up.
    /// </summary>
    /// <param name="value">The value asked for.</param>
    /// <param name="maximum">Maximum reported by the monitor.</param>
    /// <param name="allowed">Listed values, ascending; empty for a continuous range.</param>
    public static uint Coerce(uint value, uint maximum, IReadOnlyList<uint> allowed)
    {
        var usable = Usable(allowed, maximum);
        if (usable.Count == 0)
        {
            return Math.Min(value, maximum);
        }

        uint best = usable[0];
        foreach (uint candidate in usable)
        {
            if (Math.Abs((long)candidate - value) <= Math.Abs((long)best - value))
            {
                best = candidate;
            }
        }

        return best;
    }
}
