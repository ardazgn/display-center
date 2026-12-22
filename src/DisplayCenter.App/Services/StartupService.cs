using System.IO;
using System.Security;
using Microsoft.Win32;

namespace DisplayCenter.App.Services;

/// <summary>The per-user registry values behind "Start with Windows"; a fake in tests.</summary>
internal interface IRunRegistry
{
    /// <summary>The command in the Run key, or null if there is none.</summary>
    string? GetCommand();

    void SetCommand(string command);

    void DeleteCommand();

    /// <summary>What Task Manager recorded about the entry (StartupApproved\Run), or null.</summary>
    byte[]? GetApproval();
}

internal sealed class WindowsRunRegistry : IRunRegistry
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string Name = "DisplayCenter";

    public string? GetCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run);
        return key?.GetValue(Name) as string;
    }

    public void SetCommand(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        key.SetValue(Name, command, RegistryValueKind.String);
    }

    public void DeleteCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run, writable: true);
        key?.DeleteValue(Name, throwOnMissingValue: false);
    }

    public byte[]? GetApproval()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Approved);
        return key?.GetValue(Name) as byte[];
    }
}

internal enum StartupState
{
    Off,
    On,

    /// <summary>Registered, but switched off in Task Manager or Windows Settings.</summary>
    DisabledByWindows,

    /// <summary>Cannot be changed here: demo mode, or the registry cannot be read.</summary>
    Unavailable,
}

/// <summary>
/// "Start with Windows". The registry is the only record of it, so the state shown is always the real one.
/// What the user switched off in Task Manager is left alone.
/// </summary>
internal sealed class StartupService
{
    private readonly IRunRegistry? _registry;
    private readonly string _command;
    private readonly Log _log;

    /// <param name="registry">Null makes the setting unavailable (demo mode).</param>
    /// <param name="executablePath">The program to start.</param>
    /// <param name="log">For registry failures.</param>
    public StartupService(IRunRegistry? registry, string? executablePath, Log log)
    {
        _registry = string.IsNullOrEmpty(executablePath) ? null : registry;
        _command = $"\"{executablePath}\"";
        _log = log;
    }

    public StartupState State
    {
        get
        {
            if (_registry is null)
            {
                return StartupState.Unavailable;
            }

            try
            {
                if (_registry.GetCommand() is null)
                {
                    return StartupState.Off;
                }

                // Task Manager marks a disabled entry with an odd first byte.
                return _registry.GetApproval() is { Length: > 0 } approval && (approval[0] & 1) == 1
                    ? StartupState.DisabledByWindows
                    : StartupState.On;
            }
            catch (Exception e) when (IsRegistryError(e))
            {
                _log.Error("The startup entry cannot be read", e);
                return StartupState.Unavailable;
            }
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (_registry is null)
        {
            return;
        }

        try
        {
            if (enabled)
            {
                _registry.SetCommand(_command);
            }
            else
            {
                _registry.DeleteCommand();
            }
        }
        catch (Exception e) when (IsRegistryError(e))
        {
            _log.Error("The startup entry cannot be changed", e);
        }
    }

    /// <summary>Points the entry at this copy of the program if it moved, only while the user has it on.</summary>
    public void Repair()
    {
        if (State != StartupState.On)
        {
            return;
        }

        try
        {
            if (!string.Equals(_registry!.GetCommand(), _command, StringComparison.OrdinalIgnoreCase))
            {
                _registry.SetCommand(_command);
                _log.Info("The startup entry pointed elsewhere and was updated.");
            }
        }
        catch (Exception e) when (IsRegistryError(e))
        {
            _log.Error("The startup entry cannot be repaired", e);
        }
    }

    private static bool IsRegistryError(Exception e) =>
        e is SecurityException or UnauthorizedAccessException or IOException;
}
