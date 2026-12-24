using Xunit;

namespace Daoris.Hal.Wsl.Tests;

/// <summary>Which folders a distribution and Windows both reach, read from what the distribution itself has mounted (`/proc/self/mountinfo`).</summary>
public sealed class WslMountsTests
{
    public const string Root = "mount 68 37 8:32 / / rw,relatime - ext4 /dev/sdc rw,discard,errors=remount-ro,data=ordered";
    const string Native = "//wsl.localhost/Garden", Older = "//wsl$/Garden";

    /// <summary>A drive as WSL 2 mounts it by itself.</summary>
    public static string Drive(string letter, string at, int id = 0, int parent = 68) =>
        Line($@"{letter}:\134", at, $@"aname=drvfs;path={letter}:\;uid=1000;gid=1000;symlinkroot=/mnt/,mmap,access=client,msize=65536,trans=fd,rfd=5,wfd=5", id, parent);

    static string Line(string source, string at, string options, int id = 0, int parent = 68, string type = "9p", string root = "/") =>
        $"mount {(id == 0 ? 100 + letters++ : id)} {parent} 0:41 {root} {at} rw,noatime - {type} {source} rw,dirsync,{options}";

    static int letters;

    static SiteReading Read(MappedDrive[] mapped, params string[] lines) => Read("/usr/bin", mapped, lines);

    static SiteReading Read(string path, MappedDrive[] mapped, params string[] lines) => WslSites.Reading.Of(
        $"#\nHOME=/people/me\0PATH={path}\0\n#\nroot \\\\wsl.localhost\\Garden\\\n{string.Concat(lines.Prepend(Root).Select(line => line + "\n"))}#\n", "#", "Garden", mapped)!.Site;

    /// <summary>The pairs beside the distribution's own two names, which always come last.</summary>
    static SiteRoot[] Shared(SiteReading site)
    {
        Assert.Equal([new(Native, ""), new(Older, "")], site.Roots.Where(r => r.There.Length == 0 && r.Here.StartsWith("//", StringComparison.Ordinal)));
        return [.. site.Roots.Where(r => r.Here is not (Native or Older))];
    }

    public static TheoryData<string, string, string> Named => new()
    {
        { Drive("C", "/mnt/c"), "C:", "/mnt/c" },
        { Drive("d", "/d"), "D:", "/d" },                                                                               // [automount] root = /
        { Line("drvfs", "/mnt/e", @"aname=drvfs;path=E:\;uid=0;gid=0;symlinkroot=/mnt/,trans=virtio"), "E:", "/mnt/e" },   // an older WSL 2 names no source
        { Line("C:", "/mnt/c", "case=off", type: "drvfs"), "C:", "/mnt/c" },                                             // WSL 1
        { Line(@"D:\134my\040work", @"/srv/the\040work", "aname=drvfs;path=D:\\my work;uid=0"), "D:/my work", "/srv/the work" },
        { Line(@"\134\134nas\134Media\040files", "/mnt/media", @"aname=drvfs;path=UNC\nas\Media files;uid=0"), "//nas/Media files", "/mnt/media" },
        { Line("//nas/media/films/", "/films", "aname=drvfs;path=UNC\\nas\\media\\films;uid=0"), "//nas/media/films", "/films" },
        { Line("drvfs", "/mnt/media", @"aname=drvfs;path=UNC\nas\media;uid=0;symlinkroot=/mnt/"), "//nas/media", "/mnt/media" },
        { Line(@"C:\134", "/people/me/win", "aname=drvfs;path=C:\\;uid=0", root: @"/Profiles/me/a:b"), "C:/Profiles/me/a\uF03Ab", "/people/me/win" },   // a part bound elsewhere
        { Line("a1b2c3", @"/mnt/c\040d", "", type: "virtiofs") + "\ntold /mnt/c\\040d C:\\", "C:", "/mnt/c d" },
        { Line("a1b2c4", "/mnt/media", "", type: "virtiofs") + "\ntold /mnt/media \\\\nas\\media\\", "//nas/media", "/mnt/media" },
    };

    [Theory, MemberData(nameof(Named))]
    public void A_folder_of_Windows_is_named_by_where_the_distribution_mounted_it(string mount, string here, string there) =>
        Assert.Equal([new(here, there)], Shared(Read([], mount)));

    public static TheoryData<string> Others => new()
    {
        "mount 90 68 8:48 / /mnt/e rw,relatime - ext4 /dev/sdd rw",                                 // a disk of Linux where a drive would be
        "mount 91 68 0:30 / /mnt/e rw - tmpfs none rw",
        Line("drivers", "/usr/lib/wsl/drivers", "aname=drivers;fmask=222;dmask=222,trans=fd"),       // WSL's own share
        Line("drivers", "/usr/lib/wsl/drivers", "", type: "virtiofs") + "\ntold /usr/lib/wsl/drivers \\\\wsl.localhost\\Garden\\usr\\lib\\wsl\\drivers",
        Line("a1b2c3", "/mnt/e", "", type: "virtiofs"),                                              // nobody could say which folder it is
        Line("drvfs", "/mnt/e", @"aname=drvfs;path=relative;uid=0"),
        Line(@"\134\134?\134Volume{1}\134", "/mnt/e", @"aname=drvfs;path=UNC\?\Volume{1}\;uid=0"),
        "mount this is no mount",
        "mount",
    };

    [Theory, MemberData(nameof(Others))]
    public void Whatever_else_is_mounted_there_is_no_folder_of_Windows(string mount) => Assert.Empty(Shared(Read([], mount)));

    [Fact]
    public void A_mount_that_another_covers_is_not_reached()
    {
        Assert.Equal([new("D:", "/mnt/c")], Shared(Read([], Drive("C", "/mnt/c", id: 100), Drive("D", "/mnt/c", id: 101, parent: 100))));
        Assert.Empty(Shared(Read([], Drive("C", "/mnt/c", id: 100), "mount 101 68 0:30 / /mnt rw - tmpfs none rw")));
        // Listed after what covers it, and still below it: the order of the lines decides nothing.
        Assert.Equal([new("D:", "/mnt/d")], Shared(Read([], "mount 101 68 0:30 / /mnt rw - tmpfs none rw", Drive("C", "/mnt/c", id: 100), Drive("D", "/mnt/d", id: 102, parent: 101))));
    }

    [Fact]
    public void The_search_path_leaves_out_what_is_mounted_from_Windows_and_nothing_else() => Assert.Equal("/usr/bin:/mnt/c/linux/bin:/mnt/cache:/mnt/d/bin",
        Read("/usr/bin:/mnt/c/Windows:/mnt/c/linux/bin:/mnt/cache:/mnt/d/bin:/srv/share/bin", [], Drive("C", "/mnt/c", id: 100),
            "mount 101 100 8:48 / /mnt/c/linux rw - ext4 /dev/sdd rw", Line("//nas/media", "/srv/share", "aname=drvfs;path=UNC\\nas\\media;uid=0")).Environment["PATH"]);

    [Theory]
    [InlineData("//NAS/media", "//nas/Media", "Z:", "/mnt/media")]
    [InlineData("//nas/media/films", "//nas/media", "Z:", "/mnt/media/films")]
    [InlineData("//nas/media", "//nas/media/films", "Z:/films", "/mnt/media")]
    [InlineData("//nas/mediathek", "//nas/media", null, null)]
    [InlineData("//hill/media", "//nas/media", null, null)]
    public void A_letter_for_a_share_reaches_it_where_the_share_is_mounted(string share, string mounted, string? here, string? there)
    {
        var shared = Shared(Read([new("Z:", share)], Line(mounted, "/mnt/media", "aname=drvfs;path=x;uid=0")));
        // The letter first: a person's folder is named by it, and so is what a program there reports.
        Assert.Equal(here is null ? [new(mounted, "/mnt/media")] : [new(here, there!), new SiteRoot(mounted, "/mnt/media")], shared);
    }

    [Fact]
    public void A_letter_mounted_there_reaches_its_share_by_the_shares_name_too() => Assert.Equal([new("Z:", "/mnt/z"), new("//nas/media", "/mnt/z")],
        Shared(Read([new("Z:", "//nas/media"), new("Y:", "//nas/other")], Drive("Z", "/mnt/z"))));

    [Fact]
    public void A_letter_for_the_distributions_own_files_is_one_more_name_of_them()
    {
        Assert.Equal([new("W:", "")], Shared(Read([new("W:", "//wsl$/garden")])));
        // A program's paths keep the distribution's own name, so that name stands before the letter for the same folder.
        Assert.Equal([new($"{Native}/people/me/a\uF03Ab", "/people/me/a:b"), new("W:", "/people/me/a:b")], Shared(Read([new("W:", $"{Older}/people/me/a\uF03Ab")])));
        Assert.Empty(Shared(Read([new("W:", "//wsl.localhost/Gardener")])));
    }
}
