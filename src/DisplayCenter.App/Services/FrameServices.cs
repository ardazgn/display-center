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
    /// <summary>The command that takes the permission away again, to run as administrator.</summary>
    string UndoCommand { get; }

    /// <summary>Blocks until Windows has asked and the work is done; call off the UI thread.</summary>
    GrantOutcome Grant();
}

internal interface IProcessStarter
{
    /// <summary>
    /// Starts a program with administrator rights, waits for it and returns its exit code. Throws
    /// <see cref="Win32Exception"/> if it could not be started, with 1223 if the user declined.
    /// </summary>
    int RunElevated(string path, string arguments);
}

/// <summary>The names Windows uses on this PC. Reading them needs no special rights.</summary>
internal interface IAccountNames
{
    /// <summary>The local name of a built-in group, which Windows translates, or null if it is not known.</summary>
    string? LocalGroup(string sid);

    /// <summary>The signed-in account as "DOMAIN\name", or null if it is not known.</summary>
    string? CurrentUser();
}

/// <summary>
/// The command line of Windows' own "net localgroup". It is made only from names that cannot break out of their
/// quotes.
/// </summary>
internal static class NetLocalGroup
{
    public static string Program => Path.Combine(Environment.SystemDirectory, "net.exe");

    public static string? Add(IAccountNames names) => Arguments(names, "/add");

    /// <summary>The whole command that undoes it, as typed into a terminal.</summary>
    public static string Undo(IAccountNames names) =>
        "net " + (Arguments(names, "/delete")
            ?? "localgroup \"Performance Log Users\" \"DOMAIN\\user\" /delete");

    private static string? Arguments(IAccountNames names, string what)
    {
        string? group = names.LocalGroup(FrameAccess.PerformanceLogUsersSid);
        string? account = names.CurrentUser();
        if (!IsName(group) || group!.Contains('\\') || account?.Split('\\') is not [var domain, var user]
            || !IsName(domain) || !IsName(user))
        {
            return null;
        }

        return $"localgroup \"{group}\" \"{account}\" {what}";
    }

    /// <summary>Not empty, nothing that ends a quoted argument and nothing that reads as a switch.</summary>
    private static bool IsName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name[0] != '/' && !name.Any(c => c == '"' || char.IsControl(c));
}

/// <summary>
/// Runs Windows' signed "net" command elevated to add the user to the group. Nothing of this application runs
/// with administrator rights. "net" reports an account that is already a member as a failure, so what counts is
/// the membership afterwards.
/// </summary>
internal sealed class NetGroupGrant(IProcessStarter starter, IAccountNames names, Func<FrameAccessStatus> check)
    : IAccessGrant
{
    private const int Declined = 1223;
    private const int NoSuchName = 1332;
    private const int NotInGroup = 1377;

    public string UndoCommand => NetLocalGroup.Undo(names);

    public GrantOutcome Grant()
    {
        if (NetLocalGroup.Add(names) is not { } arguments)
        {
            return new(GrantResult.Failed, NoSuchName);
        }

        int code;
        try
        {
            code = starter.RunElevated(NetLocalGroup.Program, arguments);
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == Declined
                ? new(GrantResult.Declined)
                : new(GrantResult.Failed, e.NativeErrorCode);
        }

        return check().AccountMembership switch
        {
            GroupMembership.Member => new(GrantResult.Done),

            // Windows does not say for every kind of account: then "net" is all there is to go by.
            GroupMembership.Unknown when code == 0 => new(GrantResult.Done),
            _ => new(GrantResult.Failed, code != 0 ? code : NotInGroup),
        };
    }
}

internal sealed class WindowsAccountNames : IAccountNames
{
    public string? LocalGroup(string sid) =>
        Name(new SecurityIdentifier(sid)) is { } name ? name[(name.IndexOf('\\') + 1)..] : null;

    public string? CurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User is { } user ? Name(user) : null;
    }

    private static string? Name(SecurityIdentifier sid)
    {
        try
        {
            return sid.Translate(typeof(NTAccount)).Value;
        }
        catch (SystemException)
        {
            return null;
        }
    }
}

internal sealed class WindowsProcessStarter : IProcessStarter
{
    private const int Timeout = 1460;
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(2);

    public int RunElevated(string path, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(path, arguments)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(path),
        });
        if (process is null || !process.WaitForExit(Patience))
        {
            return Timeout;
        }

        return process.ExitCode;
    }
}

/// <summary>For demo mode: nothing is started and nothing changes.</summary>
internal sealed class NoGrant(IAccountNames? names = null) : IAccessGrant
{
    public string UndoCommand => names is null ? "" : NetLocalGroup.Undo(names);

    public GrantOutcome Grant() => new(GrantResult.Declined);
}

/// <summary>What the frame counter needs from the system.</summary>
/// <param name="Feed">Disposed with the application.</param>
/// <param name="Access">Only reads; may take a moment, so it is called off the UI thread.</param>
internal sealed record FrameServices(IFrameFeed Feed, Func<FrameAccessStatus> Access, IAccessGrant Grant)
{
    /// <summary>Measures nothing and changes nothing, for where the counter is not in use.</summary>
    public static FrameServices None => new(
        new NoFeed(), () => new FrameAccessStatus(false, false, GroupMembership.Unknown), new NoGrant());

    public static FrameServices Windows(IUiDispatcher ui, Log log, bool demo) => new(
        new FrameFeed(FrameRateMonitor.CreateForCurrentProcess, ui, log),
        FrameAccess.Check,
        demo
            ? new NoGrant(new WindowsAccountNames())
            : new NetGroupGrant(new WindowsProcessStarter(), new WindowsAccountNames(), FrameAccess.Check));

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
