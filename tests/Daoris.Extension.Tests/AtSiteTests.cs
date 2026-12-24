using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Windows;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Extension.Tests;

/// <summary>Programs that speak ACP where their account lives, in the distribution this computer has as its default: the real host, a real Linux and the
/// line between them. Starting a person's distribution is theirs to choose, so this runs only where DAORIS_WSL is set (note 102). It leaves nothing there.</summary>
public sealed class AtSiteTests : HostProcess
{
    sealed class SiteTheoryAttribute : TheoryAttribute
    {
        public SiteTheoryAttribute()
        {
            if (Environment.GetEnvironmentVariable("DAORIS_WSL") is not { Length: > 0 }) Skip = "DAORIS_WSL is not set: no distribution is started";
        }
    }

    void Settings(string provider, object run, params object[] accounts) =>
        File.WriteAllText(Path.Combine(Home, Scope.Machine.File(grants: false)), JsonSerializer.Serialize(new
        {
            version = 1, doors = new { run = new { kind = "act.own.run@1", @is = "own" } },
            accounts = new Dictionary<string, object[]> { [provider] = accounts },
            defaults = new { cast = new { provider, model = "hill" } },
            roles = new { builder = new { doors = new { run } } },
        }));

    [SiteTheory]
    [InlineData("grok", true, "once", false)]
    [InlineData("plot", false, "no", false)]
    [InlineData("grok", true, "once", true)]
    public async Task A_program_in_a_Linux_beside_Windows_works_under_the_roles_rules_and_hands_back_through_Daoris_s_tools(string provider, bool run, string command, bool there)
    {
        // Where the session works: a folder of this drive, or one of the distribution's own.
        var platform = new WindowsPlatform();
        var work = new WindowsPaths().FromSystem(Work);
        if (there)
        {
            var sites = platform.Processes.Sites!;
            var reading = Assert.IsType<SiteResult.Read>(await sites.OpenAsync(sites.List()[0].Id, false, default)).Reading;
            work = FilePath.Parse(reading.Roots.First(r => r.There.Length == 0).Here + reading.Home) / "_fixtures" / $"daoris-test-{Guid.NewGuid():N}";
            await platform.Files.CreateFolderAsync(work);
        }
        try { await Works(provider, run, command, work.Text); }
        finally { if (there) await platform.Files.DeleteAsync(work, tree: true); }
    }

    async Task Works(string provider, bool run, string command, string work)
    {
        var bin = Directory.CreateDirectory(Path.Combine(scratch, "bin")).FullName;
        File.WriteAllText(Path.Combine(bin, provider), File.ReadAllText(Path.Combine(Root, "tests", "Daoris.Extension.Tests", "acp-there.py")).ReplaceLineEndings("\n"));
        if (provider != "grok")
        {
            var folder = Directory.CreateDirectory(Path.Combine(scratch, "described")).FullName;
            File.WriteAllText(Path.Combine(folder, "acp.json"), $$"""{ "name": "{{provider}}", "command": ["{{provider}}", "acp"], "asks": { "classes": ["run"] } }""");
            await Done("extension", "install", folder);
        }

        // Where this provider can live is the host's to say.
        Settings(provider, false);
        var site = "";
        await Serve(async seat =>
        {
            await seat.Press("accounts", "inspect");
            site = (await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "accounts")?.Providers?
                .SingleOrDefault(p => p.Provider == provider)?.Sites.ElementAtOrDefault(1))).Id;
        });
        Settings(provider, run ? "allow" : false, new { name = "there", site, env = new { PATH = $"/mnt/{char.ToLowerInvariant(bin[0])}{bin[2..].Replace('\\', '/')}:/usr/bin:/bin" } });

        await Serve(async seat =>
        {
            await seat.Press("accounts", "inspect");
            var account = await seat.Until("settings", rows => rows.SingleOrDefault(r => r.Id == "accounts")?.Providers?
                .SingleOrDefault(p => p.Provider == provider)?.Accounts.SingleOrDefault(a => a is { Busy: false, Phase: not AccountPhase.Unchecked }));
            Assert.Equal((AccountPhase.SignedIn, "hill"), (account.Phase, account.Models?.SingleOrDefault()));

            var id = (await seat.Press("home", "start", new { role = "builder", folder = work, text = "Plant the hill" })).GetProperty("session").GetString();
            var closed = await seat.Until("home", rows => rows.SingleOrDefault(r => r.Id == $"session/{id}" && r.Evidence.Close is not null));
            Assert.Equal($"Linux 花园, command: {command}", closed.Evidence.Close!.Result);
        });
        Assert.Equal(run, File.Exists(Path.Combine(work, "made")));
    }
}
