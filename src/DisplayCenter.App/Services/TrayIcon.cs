using System.Drawing;
using System.Windows;
using DisplayCenter.App.Localization;
using Forms = System.Windows.Forms;

namespace DisplayCenter.App.Services;

/// <summary>The icon in the notification area and its menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu = new() { ShowImageMargin = false };
    private readonly Forms.ToolStripMenuItem _open = new();
    private readonly Forms.ToolStripMenuItem _rescan = new();
    private readonly Forms.ToolStripMenuItem _exit = new();
    private readonly ThemeManager _theme;

    public TrayIcon(ThemeManager theme)
    {
        _theme = theme;
        _menu.Items.AddRange([_open, _rescan, new Forms.ToolStripSeparator(), _exit]);
        _open.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _rescan.Click += (_, _) => RescanRequested?.Invoke(this, EventArgs.Empty);
        _exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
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
        _icon.Text = text["Tray.Tooltip"];
    }

    private void Restyle()
    {
        bool dark = _theme.IsDark && !SystemParameters.HighContrast;
        _menu.Renderer = dark ? new Forms.ToolStripProfessionalRenderer(new DarkColors()) : new Forms.ToolStripProfessionalRenderer();
        var text = dark ? Color.FromArgb(0xF4, 0xF1, 0xEA) : System.Drawing.SystemColors.ControlText;
        foreach (var item in new[] { _open, _rescan, _exit })
        {
            item.ForeColor = text;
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
