using Daoris.Hal.Wsl;
using Microsoft.Win32;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The letters this computer has for shares, held against what Windows saved of them. No share is opened.</summary>
public sealed class MappedDrivesTests
{
    static readonly MappedDrive[] Saved = Read();

    static MappedDrive[] Read()
    {
        if (!OperatingSystem.IsWindows()) return [];
        using var network = Registry.CurrentUser.OpenSubKey("Network");
        var saved = new List<MappedDrive>();
        foreach (var letter in network?.GetSubKeyNames() ?? [])
        {
            using var entry = network!.OpenSubKey(letter);
            if (Directory.GetLogicalDrives().Contains(letter.ToUpperInvariant() + @":\") && entry?.GetValue("RemotePath") is string share)
                saved.Add(new(letter.ToUpperInvariant() + ":", share.Replace('\\', '/')));
        }
        return [.. saved];
    }

    sealed class MappedFactAttribute : FactAttribute
    {
        public MappedFactAttribute()
        {
            if (Saved.Length == 0) Skip = "this computer has no letter for a share";
        }
    }

    [MappedFact]
    public void Each_letter_is_known_by_the_share_it_stands_for()
    {
        var found = MappedDrives.List();
        Assert.All(Saved, saved => Assert.Contains(saved, found));
        Assert.DoesNotContain(found, drive => drive.Letter == Environment.SystemDirectory[..2]);
    }
}
