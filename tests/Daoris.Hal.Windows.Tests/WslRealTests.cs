using System.Diagnostics;
using System.Text;
using Daoris.Hal.Wsl;
using Daoris.Testing;
using Xunit;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The site contract against the distribution this computer has as its default. Starting a person's distribution is theirs to choose, so these
/// run only where DAORIS_WSL names the folder under `_fixtures` for their files. Nothing is written inside the distribution, and it is left running.</summary>
public sealed class WslRealTests : IDisposable
{
    sealed class WslFactAttribute : FactAttribute
    {
        public WslFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DAORIS_WSL") is not { Length: > 0 }) Skip = "DAORIS_WSL names no folder: no distribution is started";
            else if (WslSites.Registered().Count == 0) Skip = "no distribution is registered here";
        }
    }

    static readonly TimeSpan Bound = TimeSpan.FromSeconds(30);
    static readonly WindowsPaths Paths = new();
    static readonly string Host = typeof(WslRealTests).Assembly.Location;   // run by `dotnet`: a test project builds no executable of its own
    static readonly IProcesses processes = new WindowsPlatform().Processes;   // one for all, so the distribution is read once
    readonly Scratch scratch = new(Environment.GetEnvironmentVariable("DAORIS_WSL") + "/花园 与 river's ");

    public void Dispose() => scratch.Dispose();

    async Task<(string Id, SiteReading Site)> Open()
    {
        var sites = Assert.IsAssignableFrom<ISites>(processes.Sites);
        var id = sites.List()[0].Id;
        var opened = await sites.OpenAsync(id, false, default);
        return (id, (opened as SiteResult.Read)?.Reading ?? throw new InvalidOperationException(((SiteResult.NotRead)opened).Detail));
    }

    string There(SiteReading site)
    {
        var here = Paths.FromSystem(scratch.Path).Text;
        var root = site.Roots.First(r => here.StartsWith(r.Here + "/", StringComparison.OrdinalIgnoreCase));
        return root.There + here[root.Here.Length..];
    }

    static StartSpec Sh(string id, SiteReading site, string folder, string script, params string[] arguments) =>
        new("/bin/sh", ["-c", script, "sh", .. arguments], site.Environment, FilePath.Parse(folder)) { Site = id };

    static ITree Tree(StartResult result) => result is StartResult.Started { Tree: var tree } ? tree : throw new InvalidOperationException(((StartResult.NotStarted)result).Detail);

    static async Task<(Exit Exit, string Output, string Error)> Said(ITree tree, string input = "")
    {
        await using var _ = tree;
        await tree.Input.WriteAsync(Encoding.UTF8.GetBytes(input));
        await tree.Input.DisposeAsync();
        var output = new StreamReader(tree.Output).ReadToEndAsync();
        var error = new StreamReader(tree.Error).ReadToEndAsync();
        await Task.WhenAll(output, error).WaitAsync(Bound);
        return (await tree.Exited.WaitAsync(Bound), await output, await error);
    }

    [WslFact]
    public async Task A_program_there_gets_its_folder_arguments_variables_and_input_as_given_and_both_sides_see_its_files()
    {
        var (id, site) = await Open();
        var folder = There(site);
        await File.WriteAllTextAsync(scratch.Sub("从这里 来.txt"), "来自 Windows\n");
        string[] awkward = ["plain", "with space", "", "$HOME `id` $(id)", "a\"b\\", "尾 \\", "it's", "*", "漢字 🌿", "two\nlines", "%PATH%", "--", "a\\\\\"b"];
        var given = new Dictionary<string, string>(site.Environment) { ["NOTE"] = "值 with \"quotes\"\nPATH=/nowhere", ["EMPTY"] = "", ["PATH"] = "/usr/bin:/bin" };
        var spec = Sh(id, site, folder, """
            cat "从这里 来.txt"
            pwd
            printf '%s|' "$NOTE" "${EMPTY-unset}" "${DAORIS_ENV_0-none}" "${WSLENV-none}"
            cat
            printf '写自 Linux\n' > '从那里 来.txt'
            for a; do printf '<%s>' "$a"; done
            printf '出错 here\n' >&2
            exit 7
            """.ReplaceLineEndings("\n"), awkward) with { Environment = given };

        var said = await Said(Tree(processes.Start(spec)), "一行 in\n");

        Assert.Equal($"来自 Windows\n{folder}\n{given["NOTE"]}||none|none|一行 in\n{string.Concat(awkward.Select(a => $"<{a}>"))}", said.Output);
        Assert.Equal("出错 here\n", said.Error);
        Assert.Equal(new Exit(ExitKind.Finished, 7), said.Exit);
        Assert.Equal("写自 Linux\n", await File.ReadAllTextAsync(scratch.Sub("从那里 来.txt")));
    }

    [WslFact]
    public async Task A_program_there_is_given_its_variables_and_no_others()
    {
        var (id, site) = await Open();
        var given = new Dictionary<string, string> { ["PATH"] = "/usr/bin:/bin", ["LANG"] = "C.UTF-8", ["EMPTY"] = "", ["NOTE"] = "一\nPATH=二" };
        var said = await Said(Tree(processes.Start(new("env", ["-0"], given, FilePath.Parse(There(site))) { Site = id })));
        var held = said.Output.TrimEnd('\0').Split('\0').Select(entry => entry.Split('=', 2)).ToDictionary(entry => entry[0], entry => entry[1]);
        Assert.True(held.Remove("DAORIS_TREE"));   // what its end looks for
        Assert.Equal(new Dictionary<string, string>(given) { ["PWD"] = There(site) }, held);   // the shell that placed it names the folder
    }

    /// <summary>An account that names no home has its owner's usual one, which a driver looks up from here before it starts there.</summary>
    [WslFact]
    public async Task The_owners_home_there_is_a_folder_this_system_opens_under_the_sites_root()
    {
        var (_, site) = await Open();
        var root = site.Roots.First(r => r.There.Length == 0).Here;
        var home = await new WindowsPlatform().Files.StatAsync(FilePath.Parse(root + site.Home));
        Assert.Equal(EntryKind.Folder, home?.Kind);
        Assert.Equal(root + site.Home, home!.Value.Resolved?.Text ?? root + site.Home, ignoreCase: true);
    }

    /// <summary>The end of a sign-in on a web page: the browser here reaches the program that listens there, or the site asks for the address itself.</summary>
    [WslFact]
    public async Task An_address_a_program_there_listens_on_is_reached_from_here_and_from_inside()
    {
        var (id, site) = await Open();
        var folder = There(site);
        await File.WriteAllTextAsync(scratch.Sub("back"), "回来了");
        await using var server = Tree(processes.Start(new("python3", ["-u", "-m", "http.server", "0", "--bind", "127.0.0.1"], site.Environment, FilePath.Parse(folder)) { Site = id }));
        var said = await new StreamReader(server.Output).ReadLineAsync().WaitAsync(Bound);
        var address = $"http://localhost:{said!.Split("port ")[1].Split(' ')[0]}/back?code=c&state=s";
        using var browser = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = Bound };
        Assert.Equal("回来了", await browser.GetStringAsync(address));

        ITree Ask() => Tree(processes.Start(new(site.LoopbackGet![0], site.LoopbackGet[1..], site.Environment, FilePath.Parse(folder)) { Site = id }));
        Assert.Equal(0, (await Said(Ask(), address + "\n")).Exit.Code);
        Assert.NotEqual(0, (await Said(Ask(), address.Replace("back", "gone") + "\n")).Exit.Code);
    }

    // Each says its name and id on the start's own output and lets go of it. One leads a session of its own and starts programs as long as it runs. One
    // has an environment of its own, as has the program below it, so only their descent tells whose they are.
    const string Own = """
        setsid sh -c 'echo own $$; exec >/dev/null 2>&1; while :; do sleep 0.1; done' &
        echo program $$

        """;
    const string Bare = """
        env -i /bin/sh -c '/bin/sleep 600 >/dev/null 2>&1 & echo bare $$; echo below $!; exec >/dev/null 2>&1; wait' &

        """;

    static async Task<string[]> Named(StreamReader output, int count)
    {
        var named = new string[count];
        for (var at = 0; at < count; at++) named[at] = await output.ReadLineAsync().WaitAsync(Bound) ?? throw new InvalidOperationException($"only {at} of {count} said their id");
        return named;
    }

    [WslFact]
    public async Task What_a_start_left_there_in_a_session_of_its_own_ends_with_its_group()
    {
        var (id, site) = await Open();
        var folder = There(site);
        await using var group = processes.OpenGroup();
        var tree = Tree(group.Start(Sh(id, site, folder, (Own + Bare + "exec sleep 600").ReplaceLineEndings("\n"))));
        await using var witness = await WslWitness.Of(processes, id, site, folder, await Named(new(tree.Output), 4));
        Assert.Equal("bare below own program", await witness.RunningAsync());

        var took = Stopwatch.StartNew();
        await group.DisposeAsync().AsTask().WaitAsync(Bound);

        Assert.Equal("", await witness.RunningAsync());
        Assert.True(took.Elapsed < TimeSpan.FromSeconds(10), $"the end took {took.Elapsed}");
        await witness.GoneAsync();
    }

    [WslFact]
    public async Task What_a_program_left_there_is_gone_as_its_own_end_is_told()
    {
        var (id, site) = await Open();
        var folder = There(site);
        await using var tree = Tree(processes.Start(Sh(id, site, folder, (Own + Bare + "read -r go; exit 5").ReplaceLineEndings("\n"))));
        var output = new StreamReader(tree.Output);
        await using var witness = await WslWitness.Of(processes, id, site, folder, await Named(output, 4));
        Assert.Equal("bare below own program", await witness.RunningAsync());

        var rest = output.ReadToEndAsync();
        await tree.Input.WriteAsync("\n"u8.ToArray());
        await tree.Input.FlushAsync();
        Assert.Equal(new Exit(ExitKind.Finished, 5), await tree.Exited.WaitAsync(Bound));
        Assert.Equal("", await witness.RunningAsync());
        Assert.Equal("", await rest.WaitAsync(Bound));
        await witness.GoneAsync();
    }

    /// <summary>A Daoris that crashes takes its `wsl.exe` along and nobody is left to look, so the shell above the program does. The program itself is deaf
    /// to the hangup, as a server can be.</summary>
    [WslFact]
    public async Task What_runs_there_ends_with_a_host_killed_as_a_crash_though_nobody_looks_for_it()
    {
        var (id, site) = await Open();
        var folder = There(site);
        using var host = Process.Start(new ProcessStartInfo("dotnet", [Host, "there", id, folder, ("trap '' HUP\n" + Own + Bare + "exec sleep 600").ReplaceLineEndings("\n")])
            { UseShellExecute = false, RedirectStandardOutput = true })!;
        try
        {
            await using var witness = await WslWitness.Of(processes, id, site, folder, await Named(host.StandardOutput, 4));
            Assert.Equal("bare below own program", await witness.RunningAsync());
            host.Kill();   // no code of the host runs, and this one never started what it left
            await witness.GoneAsync();
        }
        finally
        {
            if (!host.HasExited) host.Kill();
            await host.WaitForExitAsync().WaitAsync(Bound);
        }
    }

    [WslFact]
    public async Task A_program_there_that_is_asked_to_stop_ends_by_its_own_code()
    {
        var (id, site) = await Open();
        var tree = Tree(processes.Start(Sh(id, site, There(site), "trap 'echo 收尾 > done; exit 42' TERM; echo ready; while :; do sleep 0.05; done")));
        await using var _ = tree;
        Assert.Equal("ready", await new StreamReader(tree.Output).ReadLineAsync().WaitAsync(Bound));
        Assert.True(tree.RequestStop());
        Assert.Equal(new Exit(ExitKind.Stopped, 42), await tree.Exited.WaitAsync(Bound));
        Assert.Equal("收尾\n", await File.ReadAllTextAsync(scratch.Sub("done")));
    }

    [WslFact]
    public async Task A_start_that_fails_there_says_which_folder_or_program_was_not_found()
    {
        var (id, site) = await Open();
        var folder = There(site);
        var missing = await Said(Tree(processes.Start(Sh(id, site, folder + "/不在 here", "echo never"))));
        Assert.Equal((126, ""), (missing.Exit.Code, missing.Output));
        Assert.Contains("不在 here", missing.Error);
        var program = await Said(Tree(processes.Start(new("没有-program", [], site.Environment, FilePath.Parse(folder)) { Site = id })));
        Assert.Equal((127, ""), (program.Exit.Code, program.Output));
        Assert.Contains("没有-program", program.Error);
    }
}
