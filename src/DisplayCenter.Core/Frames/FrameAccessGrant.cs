using System.Globalization;
using System.Security.Principal;
using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Frames;

/// <summary>
/// The one thing the app does with administrator rights: add one user account to "Performance Log Users". The
/// app starts itself again elevated with <see cref="Argument"/> and the account's SID; that run does this and
/// nothing else, and its exit code is the result.
/// </summary>
public static class FrameAccessGrant
{
    public const string Argument = "--grant-frame-access";

    public const int Success = 0;

    /// <summary>ERROR_INVALID_PARAMETER: the arguments are not exactly the two expected.</summary>
    public const int BadArguments = 87;

    private const int MemberInAlias = 1378;

    /// <summary>Whether the arguments ask for the elevated mode, well formed or not.</summary>
    public static bool IsRequest(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(Argument, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Runs the elevated mode on this PC.</summary>
    public static int Run(IReadOnlyList<string> args) => Run(args, new WindowsLocalGroup());

    internal static int Run(IReadOnlyList<string> args, ILocalGroup group)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count != 2 || args[0] != Argument || !IsUserSidForm(args[1]) || group.IsUser(args[1]) == false)
        {
            return BadArguments;
        }

        int error = group.Add(FrameAccess.PerformanceLogUsersSid, args[1]);
        return error == MemberInAlias ? Success : error;
    }

    /// <summary>
    /// The form of the SID of a user account: a local or domain account (S-1-5-21-a-b-c-rid, not one of the
    /// built-in groups below 1000) or a Microsoft Entra account (S-1-12-1-a-b-c-d). Nothing else, and written
    /// exactly as Windows writes it.
    /// </summary>
    internal static bool IsUserSidForm(string text)
    {
        string[] parts = text.Split('-');
        bool account = parts is ["S", "1", "5", "21", _, _, _, _];
        bool entra = parts is ["S", "1", "12", "1", _, _, _, _];
        if (!(account || entra))
        {
            return false;
        }

        foreach (string part in parts.AsSpan(4))
        {
            if (!uint.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out uint value)
                || value.ToString(CultureInfo.InvariantCulture) != part)
            {
                return false;
            }
        }

        // 500 is the built-in Administrator, the only user below 1000 that signs in.
        return entra || uint.Parse(parts[^1], CultureInfo.InvariantCulture) is >= 1000 or 500;
    }
}

internal interface ILocalGroup
{
    /// <summary>Whether the SID names a user account, or null if Windows cannot tell.</summary>
    bool? IsUser(string sid);

    /// <summary>Adds the account to the local group with the given SID. Returns a Win32 error code.</summary>
    int Add(string groupSid, string userSid);
}

internal sealed class WindowsLocalGroup : ILocalGroup
{
    private const int NoSuchGroup = 1376;

    public bool? IsUser(string sid) => Advapi32.IsUserAccount(new SecurityIdentifier(sid));

    public int Add(string groupSid, string userSid)
    {
        try
        {
            // The group API wants the local name without "BUILTIN\"; Windows translates it.
            string name = new SecurityIdentifier(groupSid).Translate(typeof(NTAccount)).Value;
            return Netapi32.AddLocalGroupMember(
                name[(name.IndexOf('\\') + 1)..], new SecurityIdentifier(userSid));
        }
        catch (IdentityNotMappedException)
        {
            return NoSuchGroup;
        }
    }
}
