using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using DisplayCenter.Core.Frames;

namespace DisplayCenter.App.Services;

/// <summary>Measures frame rates in the background while asked to. Call from the UI thread.</summary>
internal interface IFrameFeed : IDisposable
{
    /// <summary>
    /// Starts measuring, or starts over. Does not block. Samples arrive on the UI thread; none arrives after
    /// <see cref="Stop"/> or a later start.
    /// </summary>
    void Start(Action<FrameSample> report);

    /// <summary>Does not block; the session is closed in the background.</summary>
    void Stop();
}

internal enum GrantResult
{
    Done,

    /// <summary>The question for administrator approval was answered with no.</summary>
    Declined,

    Failed,
}

internal readonly record struct GrantOutcome(GrantResult Result, int Error = 0);

/// <summary>Gets the signed-in user into "Performance Log Users".</summary>
internal interface IAccessGrant
{
    /// <summary>Blocks until Windows has asked and the work is done; call off the UI thread.</summary>
    GrantOutcome Grant();
}

internal interface IProcessStarter
{
    /// <summary>
    /// Starts a program with administrator rights, waits for it and returns its exit code. Throws
    /// <see cref="Win32Exception"/> if it could not be started, with 1223 if the user declined.
    /// </summary>
    int RunElevated(string path, IReadOnlyList<string> arguments);
}

/// <summary>Starts this program again, elevated, to add the user to the group.</summary>
internal sealed class ElevatedGrant(IProcessStarter starter, string? programPath, string? userSid) : IAccessGrant
{
    private const int Declined = 1223;
    private const int FileNotFound = 2;

    public static ElevatedGrant ForCurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new ElevatedGrant(new WindowsProcessStarter(), Environment.ProcessPath, identity.User?.Value);
    }

    public GrantOutcome Grant()
    {
        // Under "dotnet DisplayCenter.dll" the process is dotnet itself, which knows nothing of the argument.
        if (userSid is null || programPath is null
            || Path.GetFileNameWithoutExtension(programPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return new(GrantResult.Failed, FileNotFound);
        }

        try
        {
            int code = starter.RunElevated(programPath, [FrameAccessGrant.Argument, userSid]);
            return code == FrameAccessGrant.Success ? new(GrantResult.Done) : new(GrantResult.Failed, code);
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == Declined
                ? new(GrantResult.Declined)
                : new(GrantResult.Failed, e.NativeErrorCode);
        }
    }
}

internal sealed class WindowsProcessStarter : IProcessStarter
{
    private const int Timeout = 1460;
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    public int RunElevated(string path, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start);
        if (process is null || !process.WaitForExit(Patience))
        {
            return Timeout;
        }

        return process.ExitCode;
    }
}

/// <summary>For demo mode: nothing is started and nothing changes.</summary>
internal sealed class NoGrant : IAccessGrant
{
    public GrantOutcome Grant() => new(GrantResult.Declined);
}

/// <summary>What the frame counter needs from the system.</summary>
/// <param name="Feed">Disposed with the application.</param>
/// <param name="Access">Only reads; may take a moment, so it is called off the UI thread.</param>
/// <param name="Account">The signed-in account as "DOMAIN\name", for saying how to undo the permission.</param>
internal sealed record FrameServices(
    IFrameFeed Feed, Func<FrameAccessStatus> Access, IAccessGrant Grant, string Account)
{
    /// <summary>Measures nothing and changes nothing, for where the counter is not in use.</summary>
    public static FrameServices None => new(
        new NoFeed(), () => new FrameAccessStatus(false, false, GroupMembership.Unknown), new NoGrant(), "");

    public static FrameServices Windows(IUiDispatcher ui, Log log, bool demo) => new(
        new FrameFeed(FrameRateMonitor.CreateForCurrentProcess, ui, log),
        FrameAccess.Check,
        demo ? new NoGrant() : ElevatedGrant.ForCurrentUser(),
        $"{Environment.UserDomainName}\\{Environment.UserName}");

    private sealed class NoFeed : IFrameFeed
    {
        public void Start(Action<FrameSample> report)
        {
        }

        public void Stop()
        {
        }

        public void Dispose()
        {
        }
    }
}
