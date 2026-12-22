using DisplayCenter.Core.Sessions;

namespace DisplayCenter.Core.Discovery;

/// <summary>Turns what Windows reports into identified monitors. Pure: no operating system calls.</summary>
internal static class MonitorMatcher
{
    public static ConnectionKind Connection(uint outputTechnology) => outputTechnology switch
    {
        0 => ConnectionKind.Vga,
        4 => ConnectionKind.Dvi,
        5 => ConnectionKind.Hdmi,
        10 or 18 => ConnectionKind.DisplayPort,

        // LVDS, embedded DisplayPort, embedded UDI and "internal".
        6 or 11 or 13 or 0x8000_0000 => ConnectionKind.Internal,
        _ => ConnectionKind.Other,
    };

    public static IReadOnlyList<MatchedMonitor> Match(
        IReadOnlyList<DisplayScreen> screens, IReadOnlyList<DisplayTarget> targets)
    {
        var found = new List<MatchedMonitor>();
        foreach (var screen in screens)
        {
            // A target whose screen vanished between the two queries is simply left out.
            var own = targets.Where(t => SameName(t.GdiName, screen.GdiName)).ToList();
            var external = own.Where(t => Connection(t.OutputTechnology) != ConnectionKind.Internal).ToList();

            // One physical monitor per target is the normal case. Some drivers give none to a built-in panel.
            var paired = screen.PhysicalCount == own.Count ? own
                : screen.PhysicalCount == external.Count ? external
                : null;
            bool uncertain = own.Count > 1 && own.Select(Model).Distinct(StringComparer.Ordinal).Count() > 1;

            foreach (var target in own)
            {
                var connection = Connection(target.OutputTechnology);
                int? index = null;
                if (connection != ConnectionKind.Internal)
                {
                    int position = paired?.IndexOf(target) ?? -1;

                    // Counts that do not add up: only a single target can safely use the first handle.
                    index = position >= 0 ? position
                        : external.Count == 1 && screen.PhysicalCount > 0 ? 0
                        : null;
                }

                string model = Model(target);
                string? serial = target.Edid?.Serial;
                found.Add(new MatchedMonitor(
                    new MonitorId(model, serial ?? target.DevicePath),
                    FirstNonEmpty(target.FriendlyName, target.Edid?.Name, model),
                    screen.GdiName,
                    target.DevicePath,
                    connection,
                    target.RefreshRate,
                    screen.IsPrimary,
                    index,
                    uncertain,
                    serial));
            }
        }

        // Two units claiming the same identity: tell them apart by where they are connected.
        var shared = found.GroupBy(m => m.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return
        [
            .. found.Select(m => shared.Contains(m.Id) ? m with { Id = m.Id with { Instance = m.DevicePath } } : m),
        ];
    }

    /// <summary>
    /// Finds a previously seen monitor again. Its identity can change form when a second unit with the same
    /// serial number appears or disappears, so the device path and a serial number that is unique now also
    /// count.
    /// </summary>
    public static MatchedMonitor? Find(IReadOnlyList<MatchedMonitor> monitors, MonitorId id)
    {
        var exact = monitors.FirstOrDefault(m => m.Id == id);
        if (exact is not null)
        {
            return exact;
        }

        var sameModel = monitors.Where(m => m.Id.Model == id.Model).ToList();
        var byPath = sameModel.FirstOrDefault(m => m.DevicePath == id.Instance);
        if (byPath is not null)
        {
            return byPath;
        }

        var bySerial = sameModel.Where(m => m.Serial == id.Instance).ToList();
        return bySerial.Count == 1 ? bySerial[0] : null;
    }

    /// <summary>
    /// EDID model, taken from the registry EDID, else from CCD, else from the device path
    /// ("\\?\DISPLAY#AUS27EA#...").
    /// </summary>
    private static string Model(DisplayTarget target)
    {
        if (target.Edid?.Model is { } fromEdid)
        {
            return fromEdid;
        }

        if (target.ReportedModel is { } reported)
        {
            return reported;
        }

        var parts = target.DevicePath.Split('#');
        return parts.Length > 1 && parts[1].Length > 0 ? parts[1] : "UNKNOWN";
    }

    private static bool SameName(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    private static string FirstNonEmpty(params string?[] values) =>
        values.First(v => !string.IsNullOrWhiteSpace(v))!;
}
