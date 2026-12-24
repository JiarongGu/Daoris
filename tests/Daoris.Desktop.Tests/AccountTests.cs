using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;

namespace Daoris.Desktop.Tests;

public sealed partial class DesktopTests
{
    async Task WithAccounts(string provider, FakeProgram handler, Func<Task> visit, string? codex = null)
    {
        machine.Programs.Register(provider, handler);
        var files = machine.Files;
        var path = home.Path / Scope.Machine.File(false);
        await files.CreateFolderAsync(path.Parent!.Value);
        const string own = """{"name":"day","env":{"CODEX_HOME":"/agent-home/codex"}}""";
        await files.WriteWholeAsync(path, Encoding.UTF8.GetBytes("""
            {"version":1,"roles":{
              "claude":{"env":{"TOOL":"role"},"cast":{"provider":"claude","account":"day","model":"current"}},
              "codex":{"env":{"TOOL":"role"},"cast":{"provider":"codex","account":"day","model":"first"}}},
             "accounts":{
              "codex":[{"name":"day","env":{"CODEX_HOME":"/agent-home/codex"}}],
              "claude":[{"name":"day","env":{"CLAUDE_CONFIG_DIR":"/agent-home/claude"}}]}}
            """.Replace(own, codex ?? own, StringComparison.Ordinal)));
        await Visit(visit);
    }

    [Fact]
    public async Task Claude_login_cancels_the_admitted_tree_then_reads_identity_and_models_without_a_turn()
    {
        var wait = true;
        var switched = false;
        var discovering = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await WithAccounts("claude", async (io, killed) =>
        {
            if (io.Environment["CLAUDE_CONFIG_DIR"] != "/agent-home/claude") return 9;
            if (io.Arguments.Take(2).SequenceEqual(["auth", "login"]))
            {
                await io.Error.WriteAsync("Open https://example.org/login\n"u8.ToArray(), killed);
                if (wait) await Task.Delay(Timeout.Infinite, killed).WaitAsync(bound.Token);
            }
            else if (io.Arguments.Take(2).SequenceEqual(["auth", "status"]))
                await io.Output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new { loggedIn = true, email = switched ? "Night" : "Day" }), killed);
            else
            {
                var line = await new StreamReader(io.Input).ReadLineAsync(killed);
                if (switched)
                {
                    discovering.SetResult();
                    await Task.Delay(Timeout.Infinite, killed).WaitAsync(bound.Token);
                }
                var id = JsonElement.Parse(line!).GetProperty("request_id");
                var response = new { subtype = "success", request_id = id, response = new { models = new[] { new { value = "current" } } } };
                await io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "control_response", response }) + "\n"), killed);
            }
            return 0;
        }, async () =>
        {
            var target = new { provider = "claude", account = "day" };
            await Press(window, "accounts", "login", target);
            var attempt = await Account(window, "claude", a => a.Prompt?.Link is not null);
            Assert.Null((await Press(window, "accounts", "cancel", new { target.provider, target.account, operation = attempt.Operation })).Refusal);
            await PastInputsEnd();
            await Account(window, "claude", a => !a.Busy);
            Assert.Equal(0, machine.Programs.Alive);
            wait = false;
            await Press(window, "accounts", "login", target);
            var signed = await Account(window, "claude", a => a.Ready);
            Assert.Equal("Day", signed.Identity);
            Assert.Equal("current", Assert.Single(signed.Models!));
            Assert.Equal(0, machine.Programs.Alive);
            switched = true;
            await Press(window, "accounts", "login", target);
            await discovering.Task.WaitAsync(bound.Token);
            var operation = (await Account(window, "claude", a => a.Busy)).Operation;
            Assert.Null((await Press(window, "accounts", "cancel", new { target.provider, target.account, operation })).Refusal);
            await PastInputsEnd();
            await Incomplete("claude", "accounts.discoveryCancelled");
        });
    }

    // The stand-in runs on after its input ends, so Hal asks it to stop only once that part of its grace is over.
    async Task PastInputsEnd()
    {
        var clock = (FakeClock)machine.Programs.Clock;
        var due = clock.Now + ProgramGrace.AtInputsEnd.AfterInput;
        await clock.UntilWaiting(due, bound.Token);
        clock.Now = due;
    }

    async Task Incomplete(string provider, string reason)
    {
        var changed = await Account(window, provider, a => !a.Busy);
        Assert.Equal("Night", changed.Identity);
        Assert.Equal(AccountPhase.SignedIn, changed.Phase);
        Assert.False(changed.Ready);
        Assert.Null(changed.Models);
        Assert.Empty(changed.Usage);
        Assert.Equal(reason, changed.Problem?.Key);
        Assert.NotNull((await Press(window, "home", "preview", new { role = provider })).Refusal);
    }

    [Fact]
    public async Task Codex_correlates_the_login_and_pages_models_and_limits_for_the_selected_home()
    {
        var switched = false;
        await WithAccounts("codex", async (io, killed) =>
        {
            if (io.Environment["CODEX_HOME"] != "/agent-home/codex") return 9;
            using var reader = new StreamReader(io.Input);
            async Task Write(object value) =>
                await io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n"), killed);
            while (await reader.ReadLineAsync(killed) is { } line)
            {
                var frame = JsonElement.Parse(line);
                var method = frame.GetProperty("method").GetString();
                if (method == "initialized") continue;
                object result = method switch
                {
                    "initialize" => new { userAgent = "test" },
                    "account/login/start" => new { type = "chatgpt", loginId = "a", authUrl = "https://example.org/start" },
                    "account/read" => new { account = new { type = "chatgpt", email = switched ? "Night" : "Day" } },
                    "model/list" when switched => new { data = "invalid" },
                    "model/list" => frame.GetProperty("params").TryGetProperty("cursor", out var cursor) && cursor.GetString() == "more"
                        ? new { data = new[] { new { model = "second", id = "2" } } }
                        : new { data = new[] { new { model = "first", id = "1" } }, nextCursor = "more" },
                    "account/rateLimits/read" => new { rateLimits = new { primary = new { usedPercent = 35, windowDurationMins = 300 } } },
                    _ => throw new InvalidOperationException(),
                };
                await Write(new { id = frame.GetProperty("id"), result });
                if (method == "account/login/start")
                    foreach (var loginId in new[] { "other", "a" })
                        await Write(new { method = "account/login/completed", @params = new { loginId, success = loginId == "a" } });
            }
            return 0;
        }, async () =>
        {
            await Press(window, "accounts", "login", new { provider = "codex", account = "day" });
            var signed = await Account(window, "codex", a => a.Ready);
            Assert.Equal(["first", "second"], signed.Models);
            Assert.Equal(.35, Assert.Single(signed.Usage).Quota.Utilization);
            Assert.Equal(0, machine.Programs.Alive);
            switched = true;
            await Press(window, "accounts", "login", new { provider = "codex", account = "day" });
            await Incomplete("codex", "accounts.discoveryFailed");
            var draft = new RoleCast("codex", new("codex"), [new("codex", "first")]);
            var reply = await Press(window, "accounts", "casting", new { scope = "machine", value = draft });
            Assert.Equal([false, true], reply.Casting!.Select(c => c.CanSave));
        });
    }

    [Fact]
    public async Task Codex_at_a_site_signs_in_there_by_a_page_that_comes_back_a_pasted_address_or_a_code()
    {
        const string callback = "http://localhost:41277/auth/callback";
        var arrived = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var kinds = new List<string>();
        machine.Programs.Sites = new();
        machine.Programs.Register("ask", async (io, killed) =>   // as the site's own way to its loopback
        {
            arrived.TrySetResult($"{io.Site} {await new StreamReader(io.Input).ReadLineAsync(killed)}");
            return 0;
        });
        await WithAccounts("codex", async (io, killed) =>
        {
            if ((io.Site, io.Environment["CODEX_HOME"], io.Environment["PATH"]) != (FakeSites.Garden, FakeSites.Home + "/.codex", "/site/bin")) return 9;
            using var reader = new StreamReader(io.Input);
            async Task Write(object value) =>
                await io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + "\n"), killed);
            while (await reader.ReadLineAsync(killed) is { } line)
            {
                var frame = JsonElement.Parse(line);
                var method = frame.GetProperty("method").GetString();
                if (method == "initialized") continue;
                var code = false;
                if (method == "account/login/start")
                {
                    var kind = frame.GetProperty("params").GetProperty("type").GetString()!;
                    kinds.Add(kind);
                    code = kind == "chatgptDeviceCode";
                }
                object result = method switch
                {
                    "initialize" => new { userAgent = "test" },
                    "account/login/start" when code => new { type = "chatgptDeviceCode", loginId = "a", verificationUrl = "https://example.org/code", userCode = "AB-12" },
                    "account/login/start" => new { type = "chatgpt", loginId = "a",
                        authUrl = "https://example.org/start?state=s1&redirect_uri=" + Uri.EscapeDataString(callback) },
                    "account/read" => new { account = new { type = "chatgpt", email = "Hill" } },
                    "model/list" => new { data = new[] { new { model = "first", id = "1" } } },
                    "account/rateLimits/read" => new { },
                    _ => throw new InvalidOperationException(),
                };
                await Write(new { id = frame.GetProperty("id"), result });
                if (method != "account/login/start") continue;
                if (!code) await arrived.Task.WaitAsync(killed);
                await Write(new { method = "account/login/completed", @params = new { loginId = "a", success = true } });
            }
            return 0;
        }, async () =>
        {
            var target = new { provider = "codex", account = "day" };
            await Press(window, "accounts", "login", target);
            var waiting = await Account(window, "codex", a => a.Prompt is not null);
            Assert.True(waiting.Prompt!.Returns);
            Task<PressReply> Return(string address) => Press(window, "accounts", "return", new { target.provider, target.account, operation = waiting.Operation, address });

            Assert.Null((await Return(callback + "?code=c&state=another")).Refusal);
            await Account(window, "codex", a => a.Prompt?.Problem == "accounts.returnWrong");
            Assert.False(arrived.Task.IsCompleted);
            Assert.Null((await Return(callback + "?code=c&state=s1")).Refusal);
            Assert.Equal($"{FakeSites.Garden} {callback}?code=c&state=s1", await arrived.Task.WaitAsync(bound.Token));
            var signed = await Account(window, "codex", a => a.Ready);
            Assert.Equal(("Hill", FakeSites.Garden), (signed.Identity, signed.Site));
            Assert.Null(signed.Prompt);

            await Press(window, "accounts", "login", new { target.provider, target.account, method = "code" });
            await Account(window, "codex", a => !a.Busy && a.Ready);
            Assert.Equal(["chatgpt", "chatgptDeviceCode"], kinds);

            await Press(window, "accounts", "inspect");
            var view = await Observe(window, rows => rows.Single(r => r.Id == "accounts").Providers!.Single(p => p.Provider == "codex") is { Sites.Count: > 0 } found ? found : null);
            Assert.Equal(["", FakeSites.Garden], view.Sites.Select(s => s.Id));
            Assert.Equal(("~/.codex", true), (view.SiteHome, view.ByCode));

            machine.Programs.Sites!.Remove(FakeSites.Garden);
            await Press(window, "accounts", "refresh", target);
            await Account(window, "codex", a => a.Problem?.Key == "accounts.noSite");
        }, $$"""{"name":"day","site":"{{FakeSites.Garden}}","env":{} }""");
    }
}
