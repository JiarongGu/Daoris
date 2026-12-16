using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Host;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Daoris.Views;
using Microsoft.Web.WebView2.WinForms;
using Shenora.Core.Events;
using Shenora.Core.Ipc;
using Xunit;

namespace Daoris.Desktop.Tests;

public sealed partial class DesktopTests : IDisposable
{
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(40));
    readonly Home home;

    static string Root()
    {
        var at = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        return at;
    }

    public DesktopTests() => home = Home.Resolve(Directory.CreateDirectory(
        Path.Combine(Root(), "_fixtures", $"desktop-{Guid.NewGuid():N}")).FullName);

    static HostRuntime Fake(Home home, CodexServer? server = null)
    {
        var files = server?.Files ?? new MemoryFiles();
        var programs = server?.Processes ?? new FakeProcesses(files);
        return Program.CreateHost(home, files, programs, new FakeLoad(files, programs.Clock), programs.Clock);
    }

    async Task Seed()
    {
        using var store = new SqliteStore(Path.Combine(home.Folder, "record.db"));
        await using var kernel = Microkernel.Open(store, new FakeClock(), Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        var writer = kernel.Attach(kernel.Members[2]);
        SessionFact[] facts = [
            new SessionFact.Requested("7", "builder", new(), "/garden", "Plant bulbs", null),
            new SessionFact.Entered("7", new(1, Entry.Brief, "Plant bulbs")),
            new SessionFact.RunOpened("7", 1, new("orchard"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new SessionFact.RunClosed("7", 1, "done", RunCause.Runtime),
            new SessionFact.Became("7", SessionState.Done),
        ];
        foreach (var fact in facts) await writer.SendAdmittedAsync(fact.ToMessage()).WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Shenora_replies_and_both_events_typecheck_against_the_generated_contract()
    {
        await Seed();
        var dispatcher = new MessageDispatcher();
        var events = new EventBus();
        var module = new ViewsModule(dispatcher, events);
        var ready = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var change = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var updates = events.Subscribe("VIEWS", "CHANGE", e =>
        {
            change.TrySetResult(Assert.IsType<JsonElement>(e.Payload));
            return Task.CompletedTask;
        });
        using var listener = events.Subscribe("VIEWS", "STATUS", e =>
        {
            if (e.Payload is JsonElement data && data.GetProperty("ready").GetBoolean()) ready.TrySetResult(data);
            return Task.CompletedTask;
        });
        using var ipc = new IpcHostBridge(new() { Dispatcher = dispatcher });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(bound.Token);
        var running = module.Feed.RunAsync(Fake(home), stop.Token);
        try
        {
            await (await Task.WhenAny(ready.Task, running).WaitAsync(bound.Token));
            const string request = """{"module":"VIEWS","type":"OPEN","id":"first","payload":{"place":"session/7"}}""";
            var reply = await ipc.HandleIncomingAsync(request).WaitAsync(bound.Token);
            var data = JsonSerializer.Deserialize<JsonElement>(reply!).GetProperty("data");
            var run = data.GetProperty("snapshot").GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("kind").GetString() == "run");
            Assert.Equal("runtime", run.GetProperty("evidence").GetProperty("exit").GetProperty("cause").GetString());
            Assert.False(run.TryGetProperty("wait", out _));
            var status = await ready.Task.WaitAsync(bound.Token);
            var snapshot = data.Deserialize<OpenReply>(Messages.Json)!.Snapshot!;
            Assert.Equal(1, snapshot.Seq);
            module.Send(new(status.GetProperty("stream").GetInt64(), new(snapshot.Seq + 1, snapshot.Rows, [new("old", 3)])));
            var update = await change.Task.WaitAsync(bound.Token);
            const string expand = """{"module":"VIEWS","type":"CONTEXT","id":"second","payload":{"session":"7"}}""";
            var context = JsonSerializer.Deserialize<JsonElement>((await ipc.HandleIncomingAsync(expand).WaitAsync(bound.Token))!).GetProperty("data");
            Assert.False(context.TryGetProperty("refusal", out _));
            Assert.NotEmpty(context.GetProperty("waiting").EnumerateArray());
            const string send = """{"module":"VIEWS","type":"PRESS","id":"third","payload":{"row":"session/7","version":1,"verb":"send","payload":{"text":"more"},"operationId":"op"}}""";
            var press = JsonSerializer.Deserialize<JsonElement>((await ipc.HandleIncomingAsync(send).WaitAsync(bound.Token))!).GetProperty("data");
            Assert.Equal("views.messageRefused", press.GetProperty("refusal").GetProperty("words").GetProperty("key").GetString());
            var file = Path.Combine(home.Folder, "wire.ts");
            await File.WriteAllTextAsync(file, $$"""
                import type { OpenReply, WindowStatus, WindowChange, ContextReply, PressReply } from '../../src/Daoris.Page/src/gen/views';
                const press: PressReply = {{press.GetRawText()}};
                const open: OpenReply = {{data.GetRawText()}};
                const status: WindowStatus = {{status.GetRawText()}};
                const change: WindowChange = {{update.GetRawText()}};
                const context: ContextReply = {{context.GetRawText()}};
                """, bound.Token);
            using var check = Start("node", Path.Combine(Root(), "src/Daoris.Page/node_modules/typescript/bin/tsc"),
                "--strict", "--noEmit", "--skipLibCheck", "--target", "es2022", file);
            await Passed(check);
        }
        finally { stop.Cancel(); await running.WaitAsync(TimeSpan.FromSeconds(5)); }
    }

    Process Start(string command, params string[] args)
    {
        var start = new ProcessStartInfo(command) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        start.Environment["DAORIS_HOME"] = home.Folder;
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    async Task Passed(Process process)
    {
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(bound.Token);
            await process.WaitForExitAsync(bound.Token);
            Assert.True(process.ExitCode == 0, $"Child exited with {process.ExitCode}. {output}");
        }
        finally { End(process); }
    }

    static void End(Process process)
    {
        if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(3000); }
    }

    [Theory]
    [InlineData("en", "earlier build.*must purge")]
    [InlineData("zh-Hans", "较早版本.*必须清空")]
    public void An_earlier_home_explains_the_required_purge_in_the_native_dialog(string language, string words)
    {
        System.Globalization.CultureInfo.CurrentUICulture = new(language);
        Assert.Matches(words, ViewsModule.Describe(new EarlierBuildException()));
    }

    [Fact]
    public void The_native_dialog_reports_the_same_restart_and_cause_as_the_page()
    {
        var loss = new RuntimeService.RestartRequired("7", new IOException("record lost"));
        Assert.Equal(WindowFeed.Describe(loss), ViewsModule.Describe(loss));
    }

    [Fact]
    public async Task A_failed_host_closes_the_form_and_reaches_the_native_caller_without_a_form_dialog()
    {
        using var held = File.Open(Path.Combine(home.Folder, "host.lock"), FileMode.Create, FileAccess.Write, FileShare.Read);
        held.Write(System.Text.Encoding.UTF8.GetBytes(Environment.ProcessId.ToString()));
        held.Flush();
        using var child = Start("dotnet", typeof(DesktopTests).Assembly.Location, "fault");
        await Passed(child);
    }

    [Fact]
    public async Task Quitting_with_the_native_folder_picker_open_ends_the_desktop_and_browser()
    {
        await Seed();
        using var child = Start("dotnet", typeof(DesktopTests).Assembly.Location, "picker");
        await Passed(child);
    }

    delegate void WinEvent(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern nint SetWinEventHook(uint first, uint last, nint module, WinEvent callback, int process, uint thread, uint flags);
    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(nint window, System.Text.StringBuilder name, int length);

    static async Task OpenPicker(WebView2 view, CancellationToken until)
    {
        const uint show = 0x8002; // EVENT_OBJECT_SHOW, only in this process.
        var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WinEvent observe = (_, _, window, obj, _, _, _) =>
        {
            var name = new System.Text.StringBuilder(64);
            if (obj == 0 && GetClassName(window, name, name.Capacity) > 0 && name.ToString() == "#32770") shown.TrySetResult();
        };
        var hook = SetWinEventHook(show, show, 0, observe, Environment.ProcessId, 0, 0);
        try
        {
            await view.ExecuteScriptAsync("document.querySelector('[data-region=role-picker]').previousElementSibling.querySelector('button').click()").WaitAsync(until);
            await shown.Task.WaitAsync(until);
        }
        finally { UnhookWinEvent(hook); GC.KeepAlive(observe); }
    }

    [Fact]
    public async Task A_second_desktop_restores_the_minimized_reader_and_both_quit()
    {
        await Seed();
        var assembly = typeof(DesktopTests).Assembly.Location;
        using var first = Start("dotnet", assembly, "first");
        try
        {
            Assert.Equal("minimized", await first.StandardOutput.ReadLineAsync(bound.Token));
            Assert.True(Directory.Exists(home.WebViewData));
            using var second = Start("dotnet", assembly, "second");
            await Passed(second);
            await Passed(first);
            Assert.True(File.Exists(home.WindowState));
            using var released = File.Open(Path.Combine(home.Folder, "host.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally { End(first); }
    }

    // A real Shenora message loop in each process. Only the first may reach a form.
    [STAThread]
    static int Main(string[] args)
    {
        var profile = Home.Resolve();
        if (!profile.Folder.StartsWith(Path.Combine(Root(), "_fixtures") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return 2;
        bool verified = false, opened = false, reported = false;
        Process? browser = null;
        Application.Idle += Inspect;
        try { Program.Run(profile, Fake(profile), args); }
        catch (Exception error) when (args is ["fault"])
        {
            reported = error is IOException && error.Message.Contains("Another host");
            if (!reported) Console.WriteLine(error);
        }
        using (browser)
            if (browser is not null && !browser.WaitForExit(8000)) return 3;
        if (args is ["fault"]) return reported ? 0 : 4;
        return args is ["second"] ? opened ? 1 : 0 : verified ? 0 : 1;

        async void Inspect(object? sender, EventArgs e)
        {
            if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } form) return;
            Application.Idle -= Inspect;
            opened = true;
            if (args is ["fault"])
            {
                form.FormClosing += (_, _) =>
                {
                    if (form.Controls.OfType<WebView2>().Single().CoreWebView2 is { } core)
                        browser = Process.GetProcessById((int)core.BrowserProcessId);
                };
                return;
            }
            if (args is not ["first" or "picker"]) { form.Close(); return; }
            using var until = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var view = form.Controls.OfType<WebView2>().Single();
            var loaded = new TaskCompletionSource();
            view.NavigationCompleted += (_, e) => { if (e.IsSuccess) loaded.TrySetResult(); };
            if (view.CoreWebView2?.Source.StartsWith("https://daoris.page/", StringComparison.Ordinal) == true)
                loaded.TrySetResult();
            const string drawn = """
                function check() {
                  if (!document.querySelector('[data-region=session-item]')?.innerText.includes('Plant bulbs')) return;
                  observer.disconnect();
                  document.title = 'drawn';
                }
                const observer = new MutationObserver(check);
                observer.observe(document, { childList: true, subtree: true });
                check();
                """;
            try
            {
                await loaded.Task.WaitAsync(until.Token);
                var core = view.CoreWebView2!;
                browser = Process.GetProcessById((int)core.BrowserProcessId);
                var visible = new TaskCompletionSource();
                core.DocumentTitleChanged += (_, _) => { if (core.DocumentTitle == "drawn") visible.TrySetResult(); };
                await view.ExecuteScriptAsync(drawn).WaitAsync(until.Token);
                await visible.Task.WaitAsync(until.Token);
                if (args is ["picker"])
                {
                    await OpenPicker(view, until.Token);
                    verified = true;
                    return;
                }
                form.WindowState = FormWindowState.Minimized;
                var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                form.Resize += (_, _) => { if (form.WindowState != FormWindowState.Minimized) activated.TrySetResult(); };
                Console.WriteLine("minimized");
                await activated.Task.WaitAsync(until.Token);
                verified = true;
            }
            catch (OperationCanceledException) { }
            finally { form.Close(); }
        }
    }

    public void Dispose()
    {
        bound.Dispose();
        Directory.Delete(home.Folder, recursive: true);
    }
}
