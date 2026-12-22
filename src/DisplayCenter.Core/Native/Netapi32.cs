using System.Runtime.InteropServices;
using System.Security.Principal;

namespace DisplayCenter.Core.Native;

internal static unsafe partial class Netapi32
{
    private const string Library = "netapi32.dll";
    private const int PreferredLengthUnlimited = -1;

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int NetLocalGroupGetMembers(
        string? server, string group, int level, out nint buffer, int preferredLength,
        out int read, out int total, nint resume);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int NetLocalGroupAddMembers(string? server, string group, int level, byte** buffer, int count);

    /// <summary>Adds one account, named by its SID, to a local group. Returns the error code.</summary>
    public static int AddLocalGroupMember(string group, SecurityIdentifier member)
    {
        var sid = new byte[member.BinaryLength];
        member.GetBinaryForm(sid, 0);
        fixed (byte* pointer = sid)
        {
            // Level 0 is an array of LOCALGROUP_MEMBERS_INFO_0, each a single SID pointer.
            byte* entry = pointer;
            return NetLocalGroupAddMembers(null, group, 0, &entry, 1);
        }
    }

    [LibraryImport(Library)]
    private static partial int NetApiBufferFree(nint buffer);

    /// <summary>The SIDs of a local group's members, or null if they cannot be read.</summary>
    public static IReadOnlyList<string>? GetLocalGroupMemberSids(string group)
    {
        // Level 0 is an array of LOCALGROUP_MEMBERS_INFO_0, each a single SID pointer.
        int error = NetLocalGroupGetMembers(
            null, group, 0, out nint buffer, PreferredLengthUnlimited, out int read, out _, 0);
        try
        {
            if (error != 0)
            {
                return null;
            }

            var sids = new List<string>(read);
            for (int i = 0; i < read; i++)
            {
                sids.Add(new SecurityIdentifier(((nint*)buffer)[i]).Value);
            }

            return sids;
        }
        finally
        {
            if (buffer != 0)
            {
                _ = NetApiBufferFree(buffer);
            }
        }
    }
}
