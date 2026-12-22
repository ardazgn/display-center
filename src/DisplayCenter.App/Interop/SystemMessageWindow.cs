using System.Runtime.InteropServices;
using System.Windows.Interop;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Hotkeys;

namespace DisplayCenter.App.Interop;

/// <summary>
/// A window nobody sees that receives hotkeys and the system notifications that call for a rescan. It is a
/// top level window because broadcasts do not reach message-only windows.
/// </summary>
internal sealed partial class SystemMessageWindow : IHotkeyRegistrar, IDisposable
{
    private const int DisplayChange = 0x007E;
    private const int PowerBroadcast = 0x0218;
    private const int DeviceChange = 0x0219;
    private const int SessionChange = 0x02B1;
    private const int Hotkey = 0x0312;
    private const int ResumeAutomatic = 0x12;
    private const int ResumeSuspend = 0x07;
    private const int Suspend = 0x04;
    private const int TimeChange = 0x001E;
    private const int DeviceArrival = 0x8000;
    private const int DeviceRemoveComplete = 0x8004;
    private const int SessionUnlock = 0x8;
    private const uint NoRepeat = 0x4000;
    private const int Popup = unchecked((int)0x80000000);
    private const int ToolWindow = 0x00000080;

    private static readonly Guid MonitorInterface = new("E6F07B5F-EE97-4a90-B076-33F57BF4EAA7");

    private readonly HwndSource _source;
    private readonly nint _deviceNotification;

    public SystemMessageWindow()
    {
        _source = new HwndSource(new HwndSourceParameters("DisplayCenter.Messages", 0, 0)
        {
            WindowStyle = Popup,
            ExtendedWindowStyle = ToolWindow,
        });
        _source.AddHook(OnMessage);
        var filter = new DeviceInterfaceFilter
        {
            Size = Marshal.SizeOf<DeviceInterfaceFilter>(),
            DeviceType = 5, // device interface
            ClassGuid = MonitorInterface,
        };
        _deviceNotification = RegisterDeviceNotification(_source.Handle, ref filter, 0);
        _ = WTSRegisterSessionNotification(_source.Handle, 0);
    }

    public event Action<int>? Pressed;

    public event Action<RescanReason>? RescanNeeded;

    /// <summary>The PC is about to sleep.</summary>
    public event Action? Suspending;

    /// <summary>The clock was set, or the time zone or daylight saving changed.</summary>
    public event Action? TimeChanged;

    public bool Register(int id, HotkeyGesture gesture, bool repeats) => RegisterHotKey(
        _source.Handle, id, (uint)gesture.Modifiers | (repeats ? 0 : NoRepeat), (uint)gesture.VirtualKey);

    public void Unregister(int id) => _ = UnregisterHotKey(_source.Handle, id);

    public void Dispose()
    {
        _ = WTSUnRegisterSessionNotification(_source.Handle);
        if (_deviceNotification != 0)
        {
            _ = UnregisterDeviceNotification(_deviceNotification);
        }

        // Destroying the window also releases its hotkeys.
        _source.Dispose();
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case Hotkey:
                Pressed?.Invoke((int)wParam);
                handled = true;
                break;
            case DisplayChange:
                RescanNeeded?.Invoke(RescanReason.DisplayChange);
                break;
            case DeviceChange when wParam is DeviceArrival or DeviceRemoveComplete:
                RescanNeeded?.Invoke(RescanReason.DeviceChange);
                break;
            case TimeChange:
                TimeChanged?.Invoke();
                break;
            case PowerBroadcast when wParam == Suspend:
                Suspending?.Invoke();
                break;
            case PowerBroadcast when wParam is ResumeAutomatic or ResumeSuspend:
                RescanNeeded?.Invoke(RescanReason.Resume);
                break;
            case SessionChange when wParam == SessionUnlock:
                RescanNeeded?.Invoke(RescanReason.Unlock);
                break;
        }

        return 0;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll", EntryPoint = "RegisterDeviceNotificationW")]
    private static partial nint RegisterDeviceNotification(nint recipient, ref DeviceInterfaceFilter filter, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterDeviceNotification(nint handle);

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSRegisterSessionNotification(nint window, uint flags);

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSUnRegisterSessionNotification(nint window);

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterfaceFilter
    {
        public int Size;
        public int DeviceType;
        public int Reserved;
        public Guid ClassGuid;
        public short Name;
    }
}
