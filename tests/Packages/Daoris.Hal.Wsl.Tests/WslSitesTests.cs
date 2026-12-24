using System.Collections.Concurrent;
using System.Text;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Wsl.Tests;

/// <summary>What Daoris asks `wsl.exe` and what it makes of the answers, with a stand-in for it. No distribution is touched.</summary>
public sealed class WslSitesTests
{
    const string Garden = "wsl:1";
    static readonly Dictionary<string, string> None = [];
    static readonly FilePath Work = FilePath.Parse("/people/me/work");

    readonly ConcurrentQueue<string[]> asked = new();
    readonly WslSites wsl;
    Site[] registered = [new(Garden, "Garden")];
    MappedDrive[] mapped = [];
    Func<string[], ProgramIo, Task<int>> guest = (_, _) => Task.FromResult(0);

    public WslSitesTests()
    {
        var files = new MemoryFiles();
        files.CreateFolder(WslSites.SystemFolder);
        var programs = new FakeProcesses(files);
        programs.Register("wsl.exe", (io, _) =>
        {
            string[] arguments = [.. io.Arguments];
            asked.Enqueue(arguments);
            return guest(arguments, io);
        });
        wsl = new(programs.Start, TimeProvider.System, "wsl.exe", () => registered, () => mapped);
    }

    // -d Garden --exec /bin/sh -c script daoris, and then what the script is given.
    static string Given(string[] arguments, int at) => arguments[7 + at];
    static Task Say(Stream stream, string text) => stream.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask();
    async Task<SiteReading> Read(params string[] lines)
    {
        guest = async (arguments, io) =>
        {
            await Say(io.Output, Answer(Given(arguments, 0), string.Concat(lines.Select(line => line + "\n"))));
            return 0;
        };
        return Assert.IsType<SiteResult.Read>(await wsl.OpenAsync(Garden, true, default)).Reading;
    }

    static string Answer(string fence, string more = "") => $"{fence}\nHOME=/people/me\0PATH=/usr/bin\0\n{fence}\nroot \\\\wsl.localhost\\Garden\\\n{more}{fence}\n";

    [Fact]
    public void A_reading_keeps_what_finds_a_persons_programs_and_leaves_out_those_of_Windows()
    {
        string[] shell = ["HOME=/people/link", "PATH=/people/me/.tools/bin:/usr/bin:/mnt/c/Tools:/mnt/c:relative:/mnt/cache/bin", "SECRET=x", "https_proxy=p",
            "JAVA_HOME=/opt/java", "GOPATH=/people/me/go", "PNPM_HOME=/people/me/pnpm", "XDG_CONFIG_HOME=/people/me/set", "CODEX_HOME=/people/me/other", "SSH_AUTH_SOCK=/tmp/agent"];
        var read = WslSites.Reading.Of($"Welcome\n#\n{string.Join('\0', shell)}\0\n#\n\nhome /people/me\nroot \\\\wsl$\\Garden\\\n" +
            $"{WslMountsTests.Root}\n{WslMountsTests.Drive("C", "/mnt/c")}\n{WslMountsTests.Drive("D", "/mnt/my\\040files")}\nDAORIS_TREE=1.2.a\n#\n", "#", "Garden", []);

        Assert.NotNull(read);
        Assert.Equal("/people/me/.tools/bin:/usr/bin:/mnt/cache/bin", read.Site.Environment["PATH"]);
        Assert.Equal(["GOPATH", "HOME", "JAVA_HOME", "PATH", "PNPM_HOME", "XDG_CONFIG_HOME", "https_proxy"], read.Site.Environment.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("/people/me", read.Site.Home);
        Assert.Equal(new SiteRoot[] { new("C:", "/mnt/c"), new("D:", "/mnt/my files"), new("//wsl$/Garden", ""), new("//wsl.localhost/Garden", "") }, read.Site.Roots);
        Assert.Equal(["1.2.a"], read.Marks);
        Assert.Null(WslSites.Reading.Of("Welcome\n", "#", "Garden", []));
    }

    [Fact]
    public async Task A_site_is_read_once_and_again_only_where_it_is_asked_or_the_last_reading_failed()
    {
        guest = async (arguments, io) =>
        {
            if (Given(arguments, 1) == "login") return 1;   // a profile that ends its shell before the command
            await Say(io.Output, Answer(Given(arguments, 0)));
            return 0;
        };
        Assert.Equal("/people/me", Assert.IsType<SiteResult.Read>(await wsl.OpenAsync(Garden, false, default)).Reading.Home);
        Assert.IsType<SiteResult.Read>(await wsl.OpenAsync(Garden, false, default));
        Assert.Equal(["login", "plain"], asked.Select(a => Given(a, 1)));

        var works = guest;
        guest = async (_, io) =>
        {
            await Say(io.Error, "The garden is closed.");
            return 1;
        };
        var failed = Assert.IsType<SiteResult.NotRead>(await wsl.OpenAsync(Garden, true, default));
        Assert.Equal((SiteFailure.Unreadable, "The garden is closed."), (failed.Why, failed.Detail));
        guest = works;
        Assert.IsType<SiteResult.Read>(await wsl.OpenAsync(Garden, false, default));
        Assert.Equal(SiteFailure.Missing, Assert.IsType<SiteResult.NotRead>(await wsl.OpenAsync("wsl:2", false, default)).Why);
    }

    [Fact]
    public async Task What_a_Daoris_that_is_gone_left_there_is_ended_as_the_site_is_opened_in_one_look()
    {
        guest = async (arguments, io) =>
        {
            if (Given(arguments, 1) == "login") await Say(io.Output, Answer(Given(arguments, 0), "DAORIS_TREE=1.1.a\nDAORIS_TREE=1.1.b\nDAORIS_TREE=1.2.c\n"));   // no process of Windows has the id 1
            return 0;
        };
        Assert.IsType<SiteResult.Read>(await wsl.OpenAsync(Garden, false, default));
        Assert.Equal(["DAORIS_TREE=1.1.\nDAORIS_TREE=1.2.", "KILL"], asked.Last()[7..]);
        Assert.Equal(2, asked.Count);   // it just answered, so nobody asks whether it runs
    }

    [Fact]
    public async Task What_a_start_left_is_ended_where_wsl_exe_answers_in_UTF_16()
    {
        registered = [new(Garden, "花园")];   // its first letter is no ASCII, so the second byte says nothing
        guest = async (arguments, io) =>
        {
            if (arguments[0] == "--list") await io.Output.WriteAsync(Encoding.Unicode.GetBytes("花园\r\n"));
            return 0;
        };
        await Started().EndAsync();
        Assert.Equal("KILL", asked.Last()[^1]);
    }

    [Fact]
    public async Task An_environment_that_names_no_home_is_told_without_what_it_holds()
    {
        guest = async (arguments, io) =>
        {
            await Say(io.Output, $"{Given(arguments, 0)}\nTOKEN=secret\0PATH=/bin\0\n{Given(arguments, 0)}\n{Given(arguments, 0)}\n");
            return 0;
        };
        var failed = Assert.IsType<SiteResult.NotRead>(await wsl.OpenAsync(Garden, false, default));
        Assert.Equal(SiteFailure.Unreadable, failed.Why);
        Assert.DoesNotContain("secret", failed.Detail);
        Assert.Contains("home", failed.Detail);
    }

    [Fact]
    public void What_Docker_keeps_for_itself_is_offered_to_nobody_and_still_known()
    {
        registered = [new("wsl:2", "docker-desktop"), new(Garden, "Garden"), new("wsl:3", "docker-desktop-data")];
        Assert.Equal([new Site(Garden, "WSL: Garden")], wsl.List());
        Assert.NotNull(wsl.For("wsl:2", new("sh", [], None, Work)).Command);
    }

    [Fact]
    public void A_start_carries_its_variables_off_the_command_line_under_names_that_cross_over()
    {
        var spec = new StartSpec("codex", ["app server", "", "$HOME"], new Dictionary<string, string> { ["KEY"] = "a=b\nc", ["EMPTY"] = "" }, Work);
        var command = wsl.For(Garden, spec).Command!;

        Assert.Equal(["-d", "Garden", "--exec", "/bin/sh", "-c"], command.Arguments.Take(5));
        Assert.Equal(["/people/me/work", "=codex", "=app server", "=", "=$HOME"], command.Arguments.Skip(7));   // wsl.exe refuses an empty one
        Assert.Equal("DAORIS_ENV_0/u:DAORIS_ENV_1/u:DAORIS_ENV_2/u", command.Environment["WSLENV"]);
        Assert.StartsWith($"DAORIS_TREE={Environment.ProcessId}.", command.Environment["DAORIS_ENV_0"], StringComparison.Ordinal);
        Assert.Equal(["EMPTY=", "KEY=a=b\nc"], new[] { "1", "2" }.Select(at => command.Environment["DAORIS_ENV_" + at]).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(command.Arguments, a => a.Contains("a=b", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("wsl:2", "/people/me", "KEY", StartFailure.NotFound)]
    [InlineData(Garden, "C:/work", "KEY", StartFailure.NoWorkingFolder)]
    [InlineData(Garden, "//wsl.localhost/Garden/home", "KEY", StartFailure.NoWorkingFolder)]
    [InlineData(Garden, "/people/me", "a-b", StartFailure.Unrepresentable)]
    public void A_start_the_site_cannot_carry_is_refused_before_anything_runs(string site, string folder, string variable, StartFailure why)
    {
        var refused = wsl.For(site, new("codex", [], new Dictionary<string, string> { [variable] = "x" }, FilePath.Parse(folder)));
        Assert.Null(refused.Command);
        Assert.Equal(why, refused.Refused?.Why);
        Assert.Empty(asked);
    }

    [Fact]
    public async Task The_end_of_a_start_ends_what_it_left_and_is_tried_again_only_after_it_failed()
    {
        var (running, code) = (false, 1);
        guest = async (arguments, io) =>
        {
            if (arguments[0] != "--list") return code;
            if (running) await Say(io.Output, "Garden\n");
            return 0;
        };
        await Started().EndAsync();
        Assert.Empty(Sweeps());   // one that is stopped holds nothing, and is not started to look

        running = true;
        var left = Started();
        await Assert.ThrowsAsync<IOException>(left.EndAsync);
        code = 0;
        await left.EndAsync();
        await left.EndAsync();
        Assert.Equal(2, Sweeps().Length);
        Assert.All(Sweeps(), sweep => Assert.Equal("KILL", sweep[1]));
        Assert.Single(Sweeps().Select(sweep => sweep[0]).Distinct());
    }

    WslSites.Left Started(string program = "codex") => wsl.For(Garden, new(program, [], None, Work)).Left!;
    string[][] Sweeps() => [.. asked.Where(a => a[0] == "-d" && a[^1] == "KILL").Select(a => a[7..])];

    /// <summary>Where the shell stays above its program, its code says it has already looked. A signal's number can be the shell's own end, and what is no
    /// code of Linux says nothing.</summary>
    [Theory]
    [InlineData(true, "codex", 0, false)]
    [InlineData(true, "codex", 143, false)]
    [InlineData(true, "codex", 1, false)]
    [InlineData(true, "codex", 9, true)]
    [InlineData(true, "codex", -1, true)]
    [InlineData(true, "a=b", 0, true)]
    [InlineData(false, "codex", 0, true)]
    public async Task A_start_whose_own_shell_cleaned_up_is_not_looked_for_again(bool holds, string program, int code, bool looked)
    {
        await Read(holds ? ["holds"] : []);
        guest = async (arguments, io) =>
        {
            if (arguments[0] == "--list") await Say(io.Output, "Garden\n");
            return 0;
        };
        asked.Clear();
        var left = Started(program);
        left.Ended(code, killed: false);
        await left.EndAsync();
        Assert.Equal(looked ? ["--list", "-d"] : [], asked.Select(a => a[0]));
    }

    [Fact]
    public async Task Starts_ended_while_a_look_is_under_way_share_the_next_and_none_asks_whether_it_runs()
    {
        var (began, go) = (new TaskCompletionSource(), new TaskCompletionSource());
        guest = async (_, _) =>
        {
            began.TrySetResult();
            await go.Task;
            return 0;
        };
        WslSites.Left[] all = [.. Enumerable.Range(0, 5).Select(_ => Started())];
        all[0].Ended(0, killed: true);   // its `wsl.exe` ran until Daoris ended it, so the distribution runs
        await began.Task;
        foreach (var left in all[1..]) left.Ended(0, killed: true);
        go.SetResult();
        await Task.WhenAll(all.Select(left => left.EndAsync()));
        Assert.Equal([1, 4], Sweeps().Select(sweep => sweep[0].Split('\n').Distinct().Count()));
        Assert.Equal(2, asked.Count);
    }

    [Fact]
    public async Task What_cannot_be_ended_fails_its_own_start_alone_and_is_tried_again_as_the_site_is_read()
    {
        var (stuck, other, next, mark) = (Started(), Started(), Started(), "");
        guest = async (arguments, io) =>
        {
            if (arguments[0] == "--list") await Say(io.Output, "Garden\n");
            if (arguments[^1] != "KILL") return 0;
            if (mark.Length == 0) mark = Given(arguments, 0);
            await Say(io.Output, $"still running: 7\n{mark}\n");
            return 1;
        };
        await Assert.ThrowsAsync<IOException>(stuck.EndAsync);
        await other.EndAsync();

        asked.Clear();
        await Read(mark);
        next.Ended(0, killed: true);   // it shares the look the reading began or has the one after, so its end tells that one is over
        await next.EndAsync();
        Assert.Equal(mark, Assert.Single(Sweeps().SelectMany(sweep => sweep[0].Split('\n')).SkipLast(1)));
    }
}
