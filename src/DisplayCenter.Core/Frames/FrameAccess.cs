using System.Security.Principal;
using DisplayCenter.Core.Native;

namespace DisplayCenter.Core.Frames;

public enum GroupMembership
{
    NotMember,
    Member,

    /// <summary>Windows did not say, as can happen for domain or cloud accounts.</summary>
    Unknown,
}

/// <param name="IsAdministrator">The current token has Administrators enabled, so the process is elevated.</param>
/// <param name="GroupEnabled">The current token has "Performance Log Users" enabled.</param>
/// <param name="AccountMembership">
/// Whether the group lists the account itself. Membership through another group is not seen here;
/// it shows in <paramref name="GroupEnabled"/> after signing in.
/// </param>
public sealed record FrameAccessStatus(bool IsAdministrator, bool GroupEnabled, GroupMembership AccountMembership)
{
    /// <summary>Whether starting a session should work. Starting it is the real test.</summary>
    public bool ExpectedToWork => IsAdministrator || GroupEnabled;

    /// <summary>The account was added to the group, but Windows applies that at the next sign-in.</summary>
    public bool NeedsSignIn => !ExpectedToWork && AccountMembership == GroupMembership.Member;
}

/// <summary>Whether this process may start a trace session. Only reads.</summary>
public static class FrameAccess
{
    /// <summary>BUILTIN\Performance Log Users. Its name is translated by Windows; the SID is not.</summary>
    public const string PerformanceLogUsersSid = "S-1-5-32-559";

    private const string AdministratorsSid = "S-1-5-32-544";

    public static FrameAccessStatus Check() => Check(new WindowsAccountGroups());

    internal static FrameAccessStatus Check(IAccountGroups groups) => new(
        groups.IsEnabledInToken(AdministratorsSid),
        groups.IsEnabledInToken(PerformanceLogUsersSid),
        groups.ListsUser(PerformanceLogUsersSid) switch
        {
            true => GroupMembership.Member,
            false => GroupMembership.NotMember,
            null => GroupMembership.Unknown,
        });
}

internal interface IAccountGroups
{
    bool IsEnabledInToken(string groupSid);

    /// <summary>Whether the local group has the signed-in user as a member, or null if that cannot be read.</summary>
    bool? ListsUser(string groupSid);
}

internal sealed class WindowsAccountGroups : IAccountGroups
{
    public bool IsEnabledInToken(string groupSid)
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(new SecurityIdentifier(groupSid));
    }

    public bool? ListsUser(string groupSid)
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (identity.User is not { } user)
            {
                return null;
            }

            // The group API wants the local name without "BUILTIN\".
            string account = new SecurityIdentifier(groupSid).Translate(typeof(NTAccount)).Value;
            var members = Netapi32.GetLocalGroupMemberSids(account[(account.IndexOf('\\') + 1)..]);
            return members?.Contains(user.Value);
        }
        catch (SystemException)
        {
            return null;
        }
    }
}
