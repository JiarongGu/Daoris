using System.Diagnostics;
using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Copies.Tests;

/// <summary>What a builder's own tools ask of its held copy: git read in-process with options Daoris fixes, a commit of everything changed on the copy's
/// branch, and a script run by Node under its permission model, the copy its only place.</summary>
[Trait("Category", "Process")]
public class BuilderToolsTests
{
    static readonly RepoId Id = new("r");
    static CancellationToken Bound => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token;
    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly string[] Identity = ["-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false"];

    static async Task<(Scratch Scratch, Copies Copies, CopyLease Lease)> Held(int leastNode = 26)
    {
        var scratch = new Scratch();
        var repo = new Repo(scratch);
        repo.Commit(".gitignore", "dep\n", "ignore");
        repo.Commit("a.txt", "one\n", "base");
        var copies = new Copies(new CopiesOptions(_ => repo.Folder, scratch.Sub("root"), scratch.Sub("state")) { Scheduler = Quiet.Scheduler(), LeastNode = leastNode, Processes = new HeldProcesses(scratch.Sub("held")) });
        return (scratch, copies, await copies.TakeAsync(new CopyRequest(Id, "q-1", "main", "test"), Bound));
    }

    static void Write(CopyLease lease, string file, string text) => File.WriteAllText(Path.Combine(lease.Path, file), text);

    [Fact]
    public async Task The_git_tools_read_the_held_copy_its_status_a_diff_of_the_work_or_the_staged_narrowed_to_paths_and_cut_past_its_bound_and_the_log_by_count_and_paths()
    {
        var (scratch, copies, lease) = await Held();
        using (scratch) using (copies)
        {
            Write(lease, "b.txt", "two\n");
            Repo.GitIn(lease.Path, true, "add", "b.txt");
            Repo.GitIn(lease.Path, true, [.. Identity, "commit", "-q", "-m", "add b"]);
            Write(lease, "a.txt", "one\nchanged\n");
            Write(lease, "c.txt", "new\n");
            Write(lease, "d.txt", "staged\n");
            Write(lease, "z.txt", new string('x', 30_000) + "\n");
            Repo.GitIn(lease.Path, true, "add", "d.txt", "z.txt");

            Assert.Equal(["## q-1", " M a.txt", "?? c.txt", "A  d.txt", "A  z.txt"], (await copies.StatusAsync(lease, Bound)).Split('\n', StringSplitOptions.RemoveEmptyEntries));
            var work = await copies.DiffAsync(lease, false, [], Bound);
            Assert.Equal((true, false), (work.Contains("+changed"), work.Contains("d.txt")));
            var staged = await copies.DiffAsync(lease, true, [], Bound);
            Assert.Equal((true, false, true), (staged.Contains("+staged"), staged.Contains("+changed"), staged.EndsWith("more characters]", StringComparison.Ordinal)));
            Assert.True(staged.Length < 21_000);   // the rest is cut with a note
            Assert.Equal("", await copies.DiffAsync(lease, false, ["b.txt"], Bound));   // narrowed to a path with no work
            Assert.Equal((1, true), ((await copies.LogAsync(lease, 1, [], Bound)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length, (await copies.LogAsync(lease, 1, [], Bound)).Contains("add b")));
            var onA = await copies.LogAsync(lease, 50, ["a.txt"], Bound);
            Assert.Equal((true, false), (onA.Contains("base"), onA.Contains("add b")));
        }
    }

    [Fact]
    public async Task A_commit_takes_everything_changed_in_the_copy_on_its_branch_and_an_empty_change_or_a_copy_off_its_branch_is_refused()
    {
        var (scratch, copies, lease) = await Held();
        using (scratch) using (copies)
        {
            Write(lease, "a.txt", "one\ntwo\n");
            Write(lease, "new.txt", "new\n");
            File.Delete(Path.Combine(lease.Path, ".gitignore"));
            var made = await copies.CommitAsync(lease, "the work\n\nCo-Authored-By: t <t@example.invalid>", Bound);

            Assert.Equal((made, made), (await copies.HeadOfAsync(lease, Bound), Repo.GitIn(lease.Path, true, "rev-parse", "q-1").Trim()));
            Assert.Equal("", Repo.GitIn(lease.Path, true, "status", "--porcelain"));
            Assert.Equal("the work\n\nCo-Authored-By: t <t@example.invalid>", Repo.GitIn(lease.Path, true, "log", "-1", "--format=%B").Trim());
            // By the repository's own identity, read from its config through the copy, never the machine's global one; with none of its own, Daoris's.
            Assert.Equal("t <t@example.invalid> | t <t@example.invalid>", Repo.GitIn(lease.Path, true, "log", "-1", "--format=%an <%ae> | %cn <%ce>").Trim());
            Repo.GitIn(lease.Path, true, "config", "--unset", "user.name");
            Write(lease, "b.txt", "b\n");
            await copies.CommitAsync(lease, "by nobody named", Bound);
            Assert.Equal("Daoris <daoris@daoris.invalid>", Repo.GitIn(lease.Path, true, "log", "-1", "--format=%an <%ae>").Trim());
            Assert.Equal("copies.refused.empty", (await Assert.ThrowsAsync<CopyRefusedException>(() => copies.CommitAsync(lease, "again", Bound))).Reason.Key);
            Repo.GitIn(lease.Path, true, "checkout", "-q", "--detach");
            Write(lease, "late.txt", "late\n");
            Assert.Equal("copies.refused.branch", (await Assert.ThrowsAsync<CopyRefusedException>(() => copies.CommitAsync(lease, "off", Bound))).Reason.Key);
        }
    }

    [Fact]
    public async Task A_script_runs_in_the_copy_under_nodes_permission_model_where_a_write_beyond_it_or_to_a_guarded_place_a_child_process_and_the_network_fail()
    {
        var (scratch, copies, lease) = await Held();
        using (scratch) using (copies)
        {
            var outside = scratch.Sub("outside.txt");
            Directory.CreateDirectory(Path.Combine(lease.Path, "src"));
            var (db, into) = (JsonSerializer.Serialize(scratch.Sub("x.db")), scratch.Sub("v.db").Replace("'", "''"));
            using var victim = Process.Start(new ProcessStartInfo("node", ["-e", "setTimeout(() => {}, 120000)"]) { CreateNoWindow = true })!;   // a process of the same user
            try
            {
                Write(lease, "ok.ts", "import fs from 'node:fs'; const n: number = 1; fs.writeFileSync('src/made.txt', String(n)); fs.writeFileSync('a.txt', 'two'); "
                    + "process.stdout.write('x'.repeat(100000) + '\\n'); console.log(Object.keys(process.env).sort().join(','));");   // a long line drains, never stalls
                Write(lease, "out.mjs", $"import fs from 'node:fs'; fs.writeFileSync({JsonSerializer.Serialize(outside)}, 'x');");
                Write(lease, "git.mjs", "import fs from 'node:fs'; fs.writeFileSync('.git', 'gitdir: elsewhere');");   // what the ruler guards: git's own, the agents' settings
                Write(lease, "claude.mjs", "import fs from 'node:fs'; fs.mkdirSync('.claude'); fs.writeFileSync('.claude/settings.local.json', '{}');");
                Write(lease, "child.mjs", "import { execFileSync } from 'node:child_process'; execFileSync('git', ['--version']);");
                Write(lease, "net.mjs", "import net from 'node:net'; net.connect(9, '127.0.0.1');");
                Write(lease, "db.mjs", $"import {{ DatabaseSync }} from 'node:sqlite'; new DatabaseSync({db}).exec('create table t(a)');");
                Write(lease, "vacuum.mjs", $"import {{ DatabaseSync }} from 'node:sqlite'; new DatabaseSync(':memory:').exec({JsonSerializer.Serialize($"vacuum into '{into}'")});");
                Write(lease, "kill.mjs", $"import {{ kill }} from 'node:process'; kill({victim.Id});");
                Write(lease, "nice.mjs", $"import os from 'node:os'; os.setPriority({victim.Id}, 19);");

                var ok = await copies.ScriptAsync(lease, "ok.ts", Minute, Bound);
                Assert.Equal((Outcome.Pass, "PATH,SystemRoot", "1"), (ok.Outcome, ok.Output.Split('\n')[^1], File.ReadAllText(Path.Combine(lease.Path, "src", "made.txt"))));
                foreach (var script in new[] { "out.mjs", "git.mjs", "claude.mjs", "child.mjs", "net.mjs", "db.mjs", "vacuum.mjs", "kill.mjs", "nice.mjs" })
                {
                    var ran = await copies.ScriptAsync(lease, script, Minute, Bound);
                    Assert.Equal((script, Outcome.Red, true), (script, ran.Outcome, ran.Output.Contains("ERR_ACCESS_DENIED") || ran.Output.Contains("ERR_UNKNOWN_BUILTIN_MODULE")));
                }
                Assert.Equal((false, false, false, false), (File.Exists(outside), Directory.Exists(Path.Combine(lease.Path, ".claude")), File.Exists(scratch.Sub("x.db")), File.Exists(scratch.Sub("v.db"))));
                Assert.DoesNotContain("elsewhere", File.ReadAllText(Path.Combine(lease.Path, ".git")));
                victim.Refresh();
                Assert.Equal((false, ProcessPriorityClass.Normal), (victim.HasExited, victim.PriorityClass));
            }
            finally { victim.Kill(); }
        }
    }

    [Fact]
    public async Task No_script_runs_under_a_node_older_than_the_least_and_a_failures_output_is_its_first_and_last_five_thousand_characters()
    {
        var (scratch, copies, lease) = await Held(leastNode: 99);
        using (scratch) using (copies)
        {
            Write(lease, "ok.mjs", "console.log('ran');");
            Assert.Equal("copies.refused.node", (await Assert.ThrowsAsync<CopyRefusedException>(() => copies.ScriptAsync(lease, "ok.mjs", Minute, Bound))).Reason.Key);
        }
        var failed = ToolOutput.Bound(new string('a', 6_000) + new string('m', 3_000) + new string('z', 6_000), true);
        Assert.Equal(new string('a', 5_000) + "\n[5000 characters cut]\n" + new string('z', 5_000), failed);
    }

    [Fact]
    public async Task A_script_past_its_bound_is_ended_and_none_runs_while_a_link_leads_out_of_the_copy()
    {
        var (scratch, copies, lease) = await Held();
        using (scratch) using (copies)
        {
            Write(lease, "spin.mjs", "for (;;) {}");
            Assert.Equal(Outcome.TimedOut, (await copies.ScriptAsync(lease, "spin.mjs", TimeSpan.FromSeconds(2), Bound)).Outcome);

            Directory.CreateDirectory(scratch.Sub("beyond"));
            Directory.CreateDirectory(Path.Combine(lease.Path, "dep"));
            SlotTests.Junction(Path.Combine(lease.Path, "dep", "out"), scratch.Sub("beyond"));   // even where the repository ignores it
            Assert.Equal("copies.refused.link-out", (await Assert.ThrowsAsync<CopyRefusedException>(() => copies.ScriptAsync(lease, "spin.mjs", TimeSpan.FromSeconds(2), Bound))).Reason.Key);
        }
    }
}
