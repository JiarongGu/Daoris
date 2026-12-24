using System.Text;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Repositories;
using Daoris.Testing;
using Xunit;

namespace Daoris.Copies.Windows.Tests;

/// <summary>A project kept in a distribution's own files, whose checkouts an agent there works in and hands back. It runs where DAORIS_WSL is set, in one
/// folder of its own under `/var/tmp` that stands for its owner's home too, and leaves the distribution running.</summary>
public sealed class SiteHandoverTests
{
    sealed class WslFactAttribute : FactAttribute
    {
        public WslFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("DAORIS_WSL") is not { Length: > 0 }) Skip = "DAORIS_WSL is not set: no distribution is started";
        }
    }

    /// <summary>The system's programs, with another folder for the home of whoever owns the site.</summary>
    sealed class Homed(IProcesses system, string home) : IProcesses, ISites
    {
        public ISites Sites => this;
        public IReadOnlyDictionary<string, string> RequiredEnvironment => system.RequiredEnvironment;
        public StringComparison VariableNames => system.VariableNames;
        public StartResult Start(StartSpec spec) => system.Start(spec);
        public IGroup OpenGroup() => system.OpenGroup();
        public string Here => system.Sites!.Here;
        public IReadOnlyList<Site> List() => system.Sites!.List();
        public async Task<SiteResult> OpenAsync(string id, bool again, CancellationToken cancel) => await system.Sites!.OpenAsync(id, again, cancel) is SiteResult.Read { Reading: var site }
            ? new SiteResult.Read(site with { Home = home, Environment = new Dictionary<string, string>(site.Environment) { ["HOME"] = home } })
            : throw new InvalidOperationException("The distribution was not read");
    }

    static async Task<string> Run(IProcesses system, string site, IReadOnlyDictionary<string, string> environment, string folder, CancellationToken ct, params string[] argv)
    {
        await using var tree = Assert.IsType<StartResult.Started>(system.Start(new(argv[0], argv[1..], environment, FilePath.Parse(folder)) { Site = site })).Tree;
        tree.Input.Close();
        var said = await Task.WhenAll(new StreamReader(tree.Output, Encoding.UTF8).ReadToEndAsync(ct), new StreamReader(tree.Error, Encoding.UTF8).ReadToEndAsync(ct));
        Assert.True((await tree.Exited.WaitAsync(ct)).Code == 0, string.Concat(said));
        return string.Concat(said).TrimEnd();
    }

    [WslFact]
    public async Task Scripts_and_links_work_there_are_saved_as_they_are_and_only_what_was_made_is_cleared()
    {
        var span = TimeSpan.FromMinutes(2);
        using var bound = new CancellationTokenSource(span);
        var (ct, clock) = (bound.Token, TimeProvider.System);
        var by = clock.GetUtcNow() + span;
        var platform = new WindowsPlatform();
        var id = platform.Processes.Sites!.List()[0].Id;
        var site = Assert.IsType<SiteResult.Read>(await platform.Processes.Sites.OpenAsync(id, false, ct)).Reading;
        var own = await Run(platform.Processes, id, site.Environment, "/", ct, "mktemp", "-d", "/var/tmp/daoris-handover.XXXXXX");
        Assert.StartsWith("/var/tmp/daoris-handover.", own);
        using var scratch = new Scratch("site handover ");
        var system = new Homed(platform.Processes, $"{own}/home");
        try
        {
            Task<string> There(string folder, string script, params string[] given) =>
                Run(system, id, new Dictionary<string, string>(site.Environment) { ["HOME"] = $"{own}/home" }, folder, ct, ["/bin/sh", "-ec", script.ReplaceLineEndings("\n"), "sh", .. given]);
            await There(own, """
                mkdir -p home outside "it's 项目/bin" "it's 项目/lib"
                echo keep > outside/keep
                cd "it's 项目"
                git init -q -b main .
                git config user.name T && git config user.email t@example.invalid
                printf '#!/bin/sh\necho "ran $(cat lib/a.txt)"\n' > bin/run.sh
                printf '#!/bin/sh\nmkdir build && uname -s > build/made\n' > bin/setup.sh
                chmod 755 bin/*.sh
                echo plain > lib/a.txt
                printf 'build/\nbin/local *.sh\nlib/private\n' > .gitignore
                printf '#!/bin/sh\necho ready\n' > 'bin/local 运行.sh'
                chmod +x 'bin/local 运行.sh'
                echo text > lib/private
                echo '{"copies":{"carry":["bin/local 运行.sh","lib/private","lib/a.txt"],"setup":["./bin/setup.sh"]}}' > daoris.json
                ln -s bin/run.sh go && ln -s lib folder && ln -s nowhere dangling
                git add -A && git commit -qm base
                """);
            var (project, root) = ($"{own}/it's 项目", site.Roots.First(r => r.There.Length == 0).Here);

            using var store = new SqliteStore(":memory:");
            await using var kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None, Attrs.None], [new(0, Effect.Allow, new("*", []))]), TimeSpan.FromMilliseconds(100), span);
            var running = (await HalService.OpenAsync(kernel.Attach(kernel.Members[0]), platform.Files, system, null, 2, span, clock, ct, platform.Repositories, new GitFixture(system, ct).Person)).RunAsync();
            var serving = (await CopiesService.OpenAsync(kernel.Attach(kernel.Members[1]), new WindowsPaths().FromSystem(scratch.Path).Text, 1 << 20, span, clock, ct,
                platform.Paths.Portable, platform.Paths.NativeSite)).RunAsync();
            var caller = kernel.Attach(kernel.Members[2]);
            var (client, hal) = (new CopyClient(caller), new HalClient(caller));

            var held = await client.TakeAsync(new(root + project, "test", "main"), "build", by, ct);
            var there = (await hal.EnvironmentAsync(by, ct, id)).Required();
            var copy = there.Folder(held.Path);
            Assert.StartsWith($"{own}/home/.daoris/copies/", copy);
            var agent = await CopySettings.ForProgramAsync(hal, there, held.Path, there.Start(), by, ct);
            Assert.Equal("ran plain\nran plain\nplain\nnowhere\nLinux", await Run(system, id, agent, copy, ct, "/bin/sh", "-c",
                "./bin/run.sh; ./go; cat folder/a.txt; readlink dangling; cat build/made; git status --short"));

            Assert.Equal("ready", await Run(system, id, agent, copy, ct, "/bin/sh", "-ec",
                "test ! -x lib/private && test -f lib/private && './bin/local 运行.sh'"));

            // What an agent there leaves: a script, links inside and out, a folder closed to writing and a second name for a file outside.
            await Run(system, id, agent, copy, ct, "/bin/sh", "-ec", """
                cp bin/run.sh new.sh && ln -s new.sh alias && ln -s "$1" out
                mkdir build/closed && ln "$1/keep" build/closed/keep && ln -s gone build/closed/dangling && ln -s "$1" build/closed/out && chmod 555 build/closed
                """.ReplaceLineEndings("\n"), "sh", $"{own}/outside");
            await using var bystander = Assert.IsType<StartResult.Started>(system.Start(new("sleep", ["600"], site.Environment, FilePath.Parse($"{own}/outside")) { Site = id })).Tree;

            // Import beside the first checkout, with a separate registration. Removing it must leave the first usable.
            var carrier = new CheckoutCarrier(kernel.Attach(kernel.Members[3]), clock, span, platform.Paths.Portable, platform.Paths.NativeSite);
            var next = Guid.NewGuid().ToString("N");
            var second = await carrier.RegisterAsync(held, CheckoutCarrier.RegistrationOf(held),
                held with { Id = next, Path = (FilePath.Parse(held.Path).Parent!.Value / next).Text }, ct);
            Assert.True(await carrier.BringThereAsync(held.Id, second, ct));
            Assert.Equal("ran plain\nnowhere", await There(there.Folder(second.Path),
                "./alias; readlink dangling; git status --short >/dev/null; echo changed > lib/a.txt"));
            await carrier.ForgetAsync(second, ct);
            Assert.Equal("ran plain", await There(copy, "./alias"));

            await client.ReturnAsync(held.Id, by, ct);
            var back = await client.ReturnAsync(held.Id, by, ct);
            Assert.True(back is { Pending: null, Save: not null }, back.Pending);
            Assert.Equal("120000 alias\n100755 new.sh\n120000 out", await There(project, "git diff-tree -r main \"$1\" | sed 's/^:[0-9]* \\([0-9]*\\) .*\\t/\\1 /'", back.Save!));
            Assert.Equal("keep\nkeep", await There(own, "ls outside; cat outside/keep; ls -A home/.daoris/copies; ls -A \"$1/.git/worktrees\" 2>/dev/null || :", project));
            Assert.False(bystander.Exited.IsCompleted);

            // It lands in the checkout its owner has open, by the Git that keeps that one.
            var (tip, save) = (await There(project, "git rev-parse main"), await There(project, "git rev-parse \"$1\"", back.Save!));
            await Run(system, id, there.Start(), project, ct, GitRoot.Publish(project, "main", tip, save));
            Assert.Equal("ran plain\nran plain", await There(project, "./new.sh; ./alias; git status --short"));

            await kernel.DisposeAsync();
            await Task.WhenAll(serving, running).WaitAsync(span, ct);
        }
        finally { await Run(platform.Processes, id, site.Environment, "/", default, "/bin/sh", "-c", "chmod -R u+rwX -- \"$1/home\"; rm -rf -- \"$1\"", "sh", own); }
    }
}
