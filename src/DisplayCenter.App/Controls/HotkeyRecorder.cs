using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Hotkeys;

namespace DisplayCenter.App.Controls;

/// <summary>
/// A box that takes the next key combination while it has the keyboard. Escape leaves it as it was,
/// Backspace or Delete removes the shortcut, Tab moves on. The data context is the shortcut's row.
/// </summary>
public class HotkeyRecorder : Button
{
    public static readonly DependencyProperty PendingProperty = DependencyProperty.Register(
        nameof(Pending), typeof(string), typeof(HotkeyRecorder), new PropertyMetadata(""));

    /// <summary>The modifiers held so far, shown while waiting for the key.</summary>
    public string Pending
    {
        get => (string)GetValue(PendingProperty);
        set => SetValue(PendingProperty, value);
    }

    private ShortcutRowViewModel? Row => DataContext as ShortcutRowViewModel;

    /// <summary>One key press. Returns false if the key should do what it normally does.</summary>
    internal bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (Row is not { } row)
        {
            return false;
        }

        if (key == Key.Tab && modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            return false;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin)
        {
            Pending = Held(modifiers);
            return true;
        }

        Pending = "";
        if (modifiers == ModifierKeys.None && key == Key.Escape)
        {
            Keyboard.ClearFocus();
        }
        else if (modifiers == ModifierKeys.None && key is Key.Back or Key.Delete)
        {
            row.Clear();
        }
        else
        {
            // The modifier bits of WPF and of RegisterHotKey are the same.
            row.Record(new HotkeyGesture((HotkeyModifiers)(int)modifiers, KeyInterop.VirtualKeyFromKey(key)));
        }

        return true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        e.Handled = HandleKey(key, Keyboard.Modifiers);
        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (Pending.Length > 0)
        {
            Pending = Held(Keyboard.Modifiers);
        }

        base.OnPreviewKeyUp(e);
    }

    protected override void OnClick()
    {
        base.OnClick();
        Focus();
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Row?.SetRecording(true);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Pending = "";
        Row?.SetRecording(false);
    }

    private static string Held(ModifierKeys modifiers)
    {
        var held = new List<string>();
        foreach (var (modifier, name) in new[]
        {
            (ModifierKeys.Control, "Ctrl"), (ModifierKeys.Alt, "Alt"),
            (ModifierKeys.Shift, "Shift"), (ModifierKeys.Windows, "Win"),
        })
        {
            if (modifiers.HasFlag(modifier))
            {
                held.Add(name);
            }
        }

        return held.Count == 0 ? "" : string.Join('+', held) + "+…";
    }
}
