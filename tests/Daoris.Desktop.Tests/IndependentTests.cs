using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;

namespace Daoris.Desktop.Tests;

public sealed partial class DesktopTests
{
    /// <summary>The desktop with all its drivers, on a computer that has Claude Code and nothing else. The person is signed in to it already, wrote down a
    /// name for the account and chose no model, role, project or tool path.</summary>
    [Theory]
    [InlineData("""{"claude":[{"name":"me","env":{}}]}""")]
    // One they tried once and no longer have, or never installed, stands before it and beside it.
    [InlineData("""{"claude":[{"name":"me","env":{}}],"codex":[{"name":"old","env":{}}],"grok":[{"name":"older","env":{}}]}""")]
    public async Task With_one_makers_program_and_nothing_chosen_plain_words_become_checked_work_and_a_conversation(string accounts)
    {
        var claude = new ClaudeProgram();
        machine.Programs.Register("claude", claude.Play);
        await machine.Files.CreateFolderAsync(FilePath.Parse("/work/garden"));
        var file = home.Path / Scope.Machine.File(false);
        await machine.Files.CreateFolderAsync(file.Parent!.Value);
        await machine.Files.WriteWholeAsync(file, Encoding.UTF8.GetBytes($$"""{"version":1,"accounts":{{accounts}}}"""));
        await Visit(async () =>
        {
            await Press(window, "accounts", "inspect");
            var read = await Observe(window, rows => rows.Single(r => r.Id == "accounts").Providers is { } all
                && all.SelectMany(p => p.Accounts).All(a => !a.Busy && (a.Ready || a.Problem is not null)) ? all : null);
            Assert.All(read.SelectMany(p => p.Accounts.Select(a => (p.Provider, Account: a))), one =>
                Assert.Equal((one.Provider == "claude", one.Provider == "claude" ? null : AccountProblem.NoProgram), (one.Account.Ready, one.Account.Problem?.Key)));

            // The words alone: no place, no role and nobody named.
            var opened = await Press(window, "home", "open", new { brief = "Write the invitation" });
            Assert.True(opened.Refusal is null, opened.Refusal?.Text);
            var done = await Observe(window, rows => { claude.Verify(); return rows.SingleOrDefault(r => r.Id == "task/" + opened.TaskId && r.Task?.Outcome?.Key == "views.record.done"); });
            var result = done.Task!.Result!;
            Assert.Equal(("Come on Saturday.", "views.review.pass"), (result.Text, result.Verdict?.Key));
            // The only maker there is reads its own work, and the result says so.
            Assert.Equal(("claude", true), (result.Reader!.Provider, result.Reader.Fallback));

            // Then somebody to talk to, with no project either.
            var talk = await Press(window, "home", "start", new { role = "writer", text = "Hello" });
            Assert.True(talk.Refusal is null, talk.Refusal?.Text);
            var id = "session/" + talk.Session;
            await Observe(window, rows => { claude.Verify(); return rows.SingleOrDefault(r => r.Id == id && r.Latest == "Hello to you" && r.Acts.Contains("send")); });
        });
        Assert.NotEmpty(claude.Runs);
        Assert.All(claude.Runs, run =>
        {
            Assert.Equal(("default", "/tools"), (run.Model, run.Environment["PATH"]));
            Assert.EndsWith("/profile/.claude", run.Environment["CLAUDE_CONFIG_DIR"], StringComparison.Ordinal);
        });
        Assert.Contains(claude.Runs, run => run.ReadOnly);
    }

    [Fact]
    public async Task Adding_the_first_account_later_is_enough_to_start_without_reopening()
    {
        var claude = new ClaudeProgram();
        machine.Programs.Register("claude", claude.Play);
        await Visit(async () =>
        {
            var before = await Press(window, "home", "preview", new { role = "writer" });
            Assert.Null(before.Preview?.Cast.Provider);
            // What the page saves for a name typed into an empty form.
            const string text = """{"version":1,"accounts":{"claude":[{"name":"me","env":{}}]}}""";
            var read = (await Press(window, "settings", "read", new { scope = "machine" })).Settings!;
            var saved = await Press(window, "settings", "write", new { scope = "machine", revision = read.Revision, replaces = read.Hash, text });
            Assert.True(saved.InForce, saved.Refusal?.Text);
            await Account(window, "claude", a => a.CanConnect);
            await Press(window, "accounts", "refresh", new { provider = "claude", account = "me" });
            await Account(window, "claude", a => a.Ready);
            var talk = await Press(window, "home", "start", new { role = "writer", text = "Hello" });
            Assert.True(talk.Refusal is null, talk.Refusal?.Text);
            await Observe(window, rows => { claude.Verify(); return rows.SingleOrDefault(r => r.Id == "session/" + talk.Session && r.Latest == "Hello to you"); });
        });
    }

    /// <summary>Claude Code as Daoris meets it: a status, a listing, and runs that write, read and talk. It has no model behind it.</summary>
    sealed class ClaudeProgram
    {
        public sealed record Run(string Model, bool ReadOnly, IReadOnlyDictionary<string, string> Environment);

        readonly List<Run> runs = [];
        Exception? failure;
        public Run[] Runs { get { lock (runs) return [.. runs]; } }

        public void Verify()
        {
            if (failure is not null) throw new InvalidOperationException("The stand-in failed.", failure);
        }

        public async Task<int> Play(ProgramIo io, CancellationToken killed)
        {
            try { return await Serve(io, killed); }
            catch (Exception e) when (!killed.IsCancellationRequested) { failure ??= e; throw; }
        }

        async Task<int> Serve(ProgramIo io, CancellationToken killed)
        {
            string? After(string flag) => io.Arguments.SkipWhile(a => a != flag).Skip(1).FirstOrDefault();
            Task Send(object value) => io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n"), killed).AsTask();
            if (io.Arguments is ["auth", "status"])
            {
                await Send(new { loggedIn = true, email = "me@example.org" });
                return 0;
            }
            var session = After("--session-id") ?? After("--resume");
            var reads = After("--tools") is not null;
            if (session is not null) lock (runs) runs.Add(new(After("--model")!, reads, io.Environment));
            using var input = new StreamReader(io.Input);
            async Task<JsonElement?> Next() => await input.ReadLineAsync(killed) is { } line ? JsonElement.Parse(line) : null;

            // Daoris answers a request of the program's with the number it had.
            async Task<JsonElement> Ask(string id, object message)
            {
                await Send(new { type = "control_request", request_id = id, request = new { subtype = "mcp_message", server_name = "daoris", message } });
                while (await Next() is { } line)
                    if (line.GetProperty("type").GetString() == "control_response" && line.GetProperty("response").GetProperty("request_id").GetString() == id)
                        return line.GetProperty("response").GetProperty("response").GetProperty("mcp_response");
                throw new EndOfStreamException();
            }

            var turn = 0;
            while (await Next() is { } line)
            {
                if (line.GetProperty("type").GetString() == "control_request")
                {
                    object answer = line.GetProperty("request").GetProperty("subtype").GetString() switch
                    {
                        "initialize" => new { models = new object[] { new { value = "default", resolvedModel = "claude-opus-5-6" }, new { value = "opus", resolvedModel = "claude-opus-5-6" } } },
                        "get_settings" => new { applied = new { model = "claude-opus-5-6" } },
                        _ => new { },
                    };
                    await Send(new { type = "control_response", response = new { subtype = "success", request_id = line.GetProperty("request_id"), response = answer } });
                    continue;
                }
                var words = line.GetProperty("message").GetProperty("content").GetString()!;
                var number = ++turn;
                var tools = (await Ask($"list{number}", new { jsonrpc = "2.0", id = 1, method = "tools/list" })).GetProperty("result").GetProperty("tools")
                    .EnumerateArray().Select(t => "mcp__daoris__" + t.GetProperty("name").GetString()).ToArray();
                await Send(new { type = "system", subtype = "init", session_id = session, model = "claude-opus-5-6", tools });
                Task Say(params object[] content) => Send(new { type = "assistant", message = new { model = "claude-opus-5-6", content } });
                if (!reads && words.Contains("Hello", StringComparison.Ordinal)) await Say(new { type = "text", text = "Hello to you" });
                else
                {
                    var given = new { result = reads ? """{"verdict":"pass","findings":"It invites."}""" : "Come on Saturday." };
                    await Say(new { type = "tool_use", id = $"use{number}", name = "mcp__daoris__hand_back", input = given });
                    await Ask($"call{number}", new { jsonrpc = "2.0", id = 2, method = "tools/call",
                        @params = new { name = "hand_back", arguments = given, _meta = new Dictionary<string, string> { ["claudecode/toolUseId"] = $"use{number}" } } });
                }
                await Send(new { type = "result", subtype = "success", is_error = false, terminal_reason = "completed" });
            }
            return 0;
        }
    }
}
