using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Driver.Claude;
using Daoris.Driver.Codex;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Xunit;

namespace Daoris.Host.Tests;

public sealed partial class LifetimeTests
{
    async Task<HostWindow> WithAccounts()
    {
        await files.WriteWholeAsync(home.Path / Scope.Machine.File(false), """
            {"version":1,"accounts":{
              "scripted":[{"name":"day","env":{"HOME":"/agent-home/day"}}],
              "codex":[{"name":"day","env":{"CODEX_HOME":"/agent-home/codex"}}],
              "claude":[{"name":"day","env":{"CLAUDE_CONFIG_DIR":"/agent-home/claude"}}]},
             "defaults":{"cast":{"provider":"scripted","model":"asked","account":"day"}}}
            """u8.ToArray());
        host = WithDriver(FakeClock.Lease, new CodexDriver([], clock), new ClaudeDriver("", [], clock));
        return await Open();
    }

    async Task<AccountView> Account(HostWindow window, string provider, Func<AccountView, bool> ready)
    {
        while (true)
        {
            var rows = window.Open(new("home")).Snapshot!.Rows;
            var item = rows.Single(r => r.Id == "accounts").Providers!.Single(p => p.Provider == provider).Accounts.Single();
            if (ready(item)) return item;
            await window.Changed.WaitAsync(bound.Token);
        }
    }

    [Fact]
    public async Task A_cancelled_attempt_cannot_overwrite_the_retry_and_a_refresh_can_report_expiry()
    {
        var calls = 0;
        driver = new("scripted")
        {
            Accounts = new("HOME", async (_, login, prompt, ct) =>
            {
                if (!login) return new(AccountPhase.Expired);
                var attempt = Interlocked.Increment(ref calls);
                prompt(new("https://example.org/login", "ABCD"));
                if (attempt == 1)
                {
                    try { await Task.Delay(Timeout.Infinite, ct).WaitAsync(bound.Token); }
                    catch (OperationCanceledException) { return new(AccountPhase.SignedIn, "Late"); }
                }
                if (attempt == 2) throw new IOException("failed");
                return new(AccountPhase.SignedIn, "Day", ["small"]);
            }),
        };
        var window = await WithAccounts();
        var target = new { provider = "scripted", account = "day" };
        Assert.Null((await Press(window, "accounts", "login", target, "first")).Refusal);
        var signing = await Account(window, "scripted", a => a.Prompt?.Code == "ABCD");
        Assert.Equal(AccountPhase.SigningIn, signing.Phase);
        await Press(window, "accounts", "cancel", new { target.provider, target.account, signing.Operation });
        await Account(window, "scripted", a => a.Phase == AccountPhase.SignedOut && !a.Busy);
        await Press(window, "accounts", "login", target, "first");
        await Press(window, "accounts", "login", target);
        await Account(window, "scripted", a => !a.Busy && a.Problem is not null);
        await Press(window, "accounts", "login", target);
        var signed = await Account(window, "scripted", a => a.Ready);
        Assert.Equal("Day", signed.Identity);
        Assert.Null(signed.Prompt);
        Assert.Equal(3, calls);
        var preview = await Press(window, "home", "preview", new { role = "builder" });
        Assert.NotNull(preview.Refusal);
        Assert.Contains("asked", preview.Refusal!.Text);
        await Press(window, "accounts", "refresh", target);
        Assert.False((await Account(window, "scripted", a => a.Phase == AccountPhase.Expired)).Ready);
        Assert.Empty(driver.Starts);
    }

    [Fact]
    public async Task Claude_login_cancels_the_admitted_tree_then_reads_identity_and_models_without_a_turn()
    {
        var wait = true;
        programs.Register("claude", async (io, killed) =>
        {
            if (io.Environment["CLAUDE_CONFIG_DIR"] != "/agent-home/claude") return 9;
            if (io.Arguments.Take(2).SequenceEqual(["auth", "login"]))
            {
                await io.Error.WriteAsync("Open https://example.org/login\n"u8.ToArray(), killed);
                if (wait) await Task.Delay(Timeout.Infinite, killed).WaitAsync(bound.Token);
            }
            else if (io.Arguments.Take(2).SequenceEqual(["auth", "status"]))
                await io.Output.WriteAsync("""{"loggedIn":true,"email":"Day"}"""u8.ToArray(), killed);
            else
            {
                var line = await new StreamReader(io.Input).ReadLineAsync(killed);
                var id = JsonElement.Parse(line!).GetProperty("request_id");
                var response = new { subtype = "success", request_id = id, response = new { models = new[] { new { value = "current" } } } };
                await io.Output.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "control_response", response }) + "\n"), killed);
            }
            return 0;
        });
        var window = await WithAccounts();
        var target = new { provider = "claude", account = "day" };
        await Press(window, "accounts", "login", target);
        var attempt = await Account(window, "claude", a => a.Prompt?.Link is not null);
        await Press(window, "accounts", "cancel", new { target.provider, target.account, attempt.Operation });
        await Account(window, "claude", a => !a.Busy);
        Assert.Equal(0, programs.Alive);
        wait = false;
        await Press(window, "accounts", "login", target);
        var signed = await Account(window, "claude", a => a.Ready);
        Assert.Equal("Day", signed.Identity);
        Assert.Equal("current", Assert.Single(signed.Models).Name);
        Assert.Equal(0, programs.Alive);
    }

    [Fact]
    public async Task Codex_correlates_the_login_and_pages_models_and_limits_for_the_selected_home()
    {
        programs.Register("codex", async (io, killed) =>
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
                    "account/read" => new { account = new { type = "chatgpt", email = "Day" } },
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
        });
        var window = await WithAccounts();
        await Press(window, "accounts", "login", new { provider = "codex", account = "day" });
        var signed = await Account(window, "codex", a => a.Ready);
        Assert.Equal(["first", "second"], signed.Models.Select(m => m.Name));
        Assert.Equal(.35, Assert.Single(signed.Usage).Quota.Utilization);
        Assert.Equal(0, programs.Alive);
    }
}
