using System.Drawing;
using System.Windows;
using DisplayCenter.App.Localization;
using Forms = System.Windows.Forms;

namespace DisplayCenter.App.Services;

/// <summary>A profile as the tray menu lists it.</summary>
internal sealed record TrayProfile(string Id, string Name, bool IsActive);

/// <summary>The icon in the notification area and its menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.ToolStripMenuItem _open = new();
    private readonly Forms.ToolStripMenuItem _rescan = new();
    private readonly Forms.ToolStripMenuItem _exit = new();
    private readonly Forms.ToolStripMenuItem _crosshair = new();
    private readonly Forms.ToolStripMenuItem _timer = new();
    private readonly Forms.ToolStripMenuItem _fps = new();
    private readonly Func<(bool Crosshair, bool Timer, bool Fps)> _tools;
    private readonly ThemeManager _theme;
    private readonly Forms.ToolStripSeparator _profilesEnd = new();
    private readonly List<Forms.ToolStripMenuItem> _profileItems = [];
    private readonly Func<IReadOnlyList<TrayProfile>> _profiles;
    private readonly Forms.ToolStripMenuItem _next = new() { Enabled = false };
    private readonly Forms.ToolStripMenuItem _pause = new();
    private readonly Forms.ToolStripSeparator _scheduleEnd = new();
    private readonly Func<(string Next, bool Paused)?> _schedule;

    public TrayIcon(
        ThemeManager theme,
        Func<IReadOnlyList<TrayProfile>> profiles,
        Func<(bool Crosshair, bool Timer, bool Fps)> tools,
        Func<(string Next, bool Paused)?> schedule)
    {
        _schedule = schedule;
        _tools = tools;
        _theme = theme;
        _profiles = profiles;
        _menu.ShowImageMargin = false;
        _menu.ShowCheckMargin = true;
        _menu.Opening += (_, _) =>
        {
            ListProfiles();
            ShowSchedule();
            (_crosshair.Checked, _timer.Checked, _fps.Checked) = _tools();
        };
        _menu.Items.AddRange(
        [
            _open, new Forms.ToolStripSeparator(), _next, _pause, _scheduleEnd, _profilesEnd,
            _crosshair, _timer, _fps, new Forms.ToolStripSeparator(), _rescan, _exit,
        ]);
        _crosshair.Click += (_, _) => CrosshairRequested?.Invoke(this, EventArgs.Empty);
        _timer.Click += (_, _) => TimerRequested?.Invoke(this, EventArgs.Empty);
        _fps.Click += (_, _) => FpsRequested?.Invoke(this, EventArgs.Empty);
        _open.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _rescan.Click += (_, _) => RescanRequested?.Invoke(this, EventArgs.Empty);
        _exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _pause.Click += (_, _) => PauseRequested?.Invoke(this, !_pause.Checked);
        _icon = new Forms.NotifyIcon { Icon = LoadIcon(), ContextMenuStrip = _menu };
        _icon.MouseDown += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                Pressed?.Invoke(this, EventArgs.Empty);
            }
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                Clicked?.Invoke(this, EventArgs.Empty);
            }
        };
        _theme.Changed += OnThemeChanged;
        Localizer.Instance.LanguageChanged += OnLanguageChanged;
        Retranslate();
        Restyle();
        _icon.Visible = true;
    }

    public event EventHandler? Pressed;

    public event EventHandler? Clicked;

    public event EventHandler? OpenRequested;

    public event EventHandler? RescanRequested;

    public event EventHandler? ExitRequested;

    public event EventHandler? CrosshairRequested;

    /// <summary>Pause the schedule until tomorrow, or with false, end the pause.</summary>
    public event EventHandler<bool>? PauseRequested;

    /// <summary>Show or hide the timer.</summary>
    public event EventHandler? TimerRequested;

    /// <summary>Show or hide the frame counter.</summary>
    public event EventHandler? FpsRequested;

    /// <summary>A profile was chosen in the menu; the argument is its id.</summary>
    public event EventHandler<string>? ProfileRequested;

    public void Notify(string message) =>
        _icon.ShowBalloonTip(5000, "Display Center", message, Forms.ToolTipIcon.Warning);

    public void Dispose()
    {
        _theme.Changed -= OnThemeChanged;
        Localizer.Instance.LanguageChanged -= OnLanguageChanged;
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }

    /// <summary>The next entry and the pause, only while the schedule is on.</summary>
    private void ShowSchedule()
    {
        var state = _schedule();
        _next.Visible = _pause.Visible = _scheduleEnd.Visible = state is not null;
        if (state is { } s)
        {
            _next.Text = s.Next.Replace("&", "&&", StringComparison.Ordinal);
            _pause.Checked = s.Paused;
        }
    }

    /// <summary>The profiles sit between their two separators, the one in use with a check mark.</summary>
    private void ListProfiles()
    {
        foreach (var old in _profileItems)
        {
            _menu.Items.Remove(old);
            old.Dispose();
        }

        _profileItems.Clear();
        var profiles = _profiles();
        _profilesEnd.Visible = profiles.Count > 0;
        int at = _menu.Items.IndexOf(_profilesEnd);
        foreach (var profile in profiles)
        {
            // "&" would mark an access key.
            var item = new Forms.ToolStripMenuItem(profile.Name.Replace("&", "&&", StringComparison.Ordinal))
            {
                Checked = profile.IsActive,
                ForeColor = _open.ForeColor,
            };
            item.Click += (_, _) => ProfileRequested?.Invoke(this, profile.Id);
            _profileItems.Add(item);
            _menu.Items.Insert(at++, item);
        }
    }

    private static Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(
            new Uri("/DisplayCenter;component/Assets/app.ico", UriKind.Relative));
        using var stream = resource!.Stream;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    private void OnThemeChanged(object? sender, EventArgs e) => Restyle();

    private void OnLanguageChanged(object? sender, EventArgs e) => Retranslate();

    private void Retranslate()
    {
        var text = Localizer.Instance;
        _open.Text = text["Tray.Open"];
        _rescan.Text = text["Tray.Rescan"];
        _exit.Text = text["Tray.Exit"];
        _crosshair.Text = text["Tray.Crosshair"];
        _timer.Text = text["Tray.Timer"];
        _fps.Text = text["Tray.Fps"];
        _pause.Text = text["Tray.Pause"];
        _icon.Text = text["Tray.Tooltip"];
    }

    private void Restyle()
    {
        bool dark = _theme.IsDark && !SystemParameters.HighContrast;
        _menu.Renderer = dark ? new DarkRenderer() : new Forms.ToolStripProfessionalRenderer();
        var text = dark ? Color.FromArgb(0xF4, 0xF1, 0xEA) : System.Drawing.SystemColors.ControlText;
        foreach (var item in new[] { _open, _next, _pause, _crosshair, _timer, _fps, _rescan, _exit })
        {
            item.ForeColor = text;
        }
    }

    /// <summary>The stock check mark is black on any background.</summary>
    private sealed class DarkRenderer() : Forms.ToolStripProfessionalRenderer(new DarkColors())
    {
        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
        {
            var box = e.ImageRectangle;
            using var pen = new Pen(Color.FromArgb(0xFF, 0x5A, 0x2B), Math.Max(2f, box.Height / 8f));
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, new[]
            {
                new PointF(box.Left + (box.Width * 0.2f), box.Top + (box.Height * 0.52f)),
                new PointF(box.Left + (box.Width * 0.42f), box.Top + (box.Height * 0.74f)),
                new PointF(box.Left + (box.Width * 0.82f), box.Top + (box.Height * 0.28f)),
            });
        }
    }

    private sealed class DarkColors : Forms.ProfessionalColorTable
    {
        private static readonly Color Surface = Color.FromArgb(0x1C, 0x1E, 0x22);
        private static readonly Color Hover = Color.FromArgb(0x30, 0x33, 0x39);
        private static readonly Color Line = Color.FromArgb(0x2E, 0x30, 0x35);

        public override Color ToolStripDropDownBackground => Surface;

        public override Color ImageMarginGradientBegin => Surface;

        public override Color ImageMarginGradientMiddle => Surface;

        public override Color ImageMarginGradientEnd => Surface;

        public override Color MenuBorder => Line;

        public override Color MenuItemBorder => Hover;

        public override Color MenuItemSelected => Hover;

        public override Color SeparatorDark => Line;

        public override Color SeparatorLight => Surface;
    }
}
