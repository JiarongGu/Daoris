using System.Runtime.InteropServices;
using System.Text;
using Daoris.Hal.Wsl;

namespace Daoris.Hal.Windows;

/// <summary>The letters that stand for a share, as Windows keeps them for this person. Asking opens no share, so one out of reach holds nothing up.</summary>
static class MappedDrives
{
    const int Longest = 32767;

    public static IReadOnlyList<MappedDrive> List()
    {
        var found = new List<MappedDrive>();
        foreach (var drive in DriveInfo.GetDrives().Where(drive => drive.DriveType == DriveType.Network))
        {
            var (letter, share, length) = (drive.Name[..2], new StringBuilder(Longest), Longest);
            if (WNetGetConnectionW(letter, share, ref length) == 0) found.Add(new(letter, share.ToString().Replace('\\', '/').TrimEnd('/')));
        }
        return found;
    }

    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    static extern int WNetGetConnectionW(string letter, StringBuilder share, ref int length);
}
