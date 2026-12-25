using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Daoris.Desktop.Tests;
using Daoris.Host;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Xunit;

namespace Daoris.Desktop.E2E.Tests;

public sealed class WindowTests : DesktopFixture
{
    [Theory]
    [InlineData("inspect")]
    [InlineData("previous")]
    public async Task Keyboard_inspection_keeps_focus_and_never_pages_back_into_changed_evidence(string scenario)
    {
        await Seed();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, scenario);
        await Passed(child);
    }

    [Fact]
    public async Task A_failed_host_closes_the_form_and_reaches_the_native_caller_without_a_form_dialog()
    {
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "fault");
        await Passed(child);
    }

    [Theory]
    [InlineData("runtime")]
    [InlineData("page")]
    [InlineData("script")]
    public async Task A_window_that_has_no_page_to_show_ends_and_names_what_is_missing(string part)
    {
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, part);
        await Passed(child);
    }

    [Fact]
    public async Task A_machine_set_up_for_development_shows_the_page_that_came_with_the_program()
    {
        await Seed();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "development");
        await Passed(child);
    }

    // What an incomplete copy or another computer lacks, for this process alone. Answers what the person has to be told of it.
    static string Without(string part, string folder)
    {
        if (part is "runtime")
        {
            Environment.SetEnvironmentVariable("WEBVIEW2_BROWSER_EXECUTABLE_FOLDER", folder);
            return folder;
        }
        var built = Path.Combine(AppContext.BaseDirectory, "page");
        AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", Path.Combine(folder, "app"));
        if (part is "page") return "index.html";
        // An earlier build can have left its own beside it.
        var script = Assert.Single(Directory.GetFiles(Path.Combine(built, "assets"), "*.js"), file => File.ReadAllText(Path.Combine(built, "index.html")).Contains(Path.GetFileName(file)));
        foreach (var file in Directory.GetFiles(built, "*", SearchOption.AllDirectories).Where(file => file != script))
        {
            var copy = Path.Combine(folder, "app", "page", Path.GetRelativePath(built, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        return Path.GetFileName(script);
    }

    [Fact]
    public async Task Quitting_with_the_native_folder_picker_open_ends_the_desktop_and_browser()
    {
        await Seed();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "picker");
        await Passed(child);
    }

    [Fact]
    public async Task The_window_saves_the_result_as_plain_text()
    {
        await Seed();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "save");
        await Passed(child);
    }

    [Fact]
    public async Task An_earlier_home_is_brought_along_in_the_systems_own_dialog()
    {
        await Seed();
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(home.Folder, "record.db")};Pooling=False"))
        {
            db.Open();
            using var back = db.CreateCommand();
            back.CommandText = $"UPDATE meta SET value='{Kernel.SqliteStore.Version - 1}' WHERE key='version'";
            Assert.Equal(1, back.ExecuteNonQuery());
        }
        var brought = $"{home.Folder}-{Kernel.SqliteStore.Version}";
        try
        {
            using (var later = Start("dotnet", typeof(WindowTests).Assembly.Location, "later")) await Passed(later);
            Assert.False(Directory.Exists(brought));
            using (var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "bring")) await Passed(child);
            Assert.True(File.Exists(Path.Combine(brought, "record.db")));
        }
        finally { if (Directory.Exists(brought)) Directory.Delete(brought, recursive: true); }
    }

    // The same STA and process harness as the rest of the window tests.
    static int Bring(string profile, bool taken)
    {
        var (home, into) = Home.OpeningAsync(Drivers.Installed.Platform, profile).GetAwaiter().GetResult();
        var pages = new List<string>();
        var brought = EarlierHome.Bring(Drivers.Installed.Start(home), home, into!, page =>
        {
            pages.Add($"{page.Heading} {page.Text}");
            Console.WriteLine(pages[^1]);
            // The page that shows how far it is goes on by itself.
            if (page.ProgressBar!.State != TaskDialogProgressBarState.Marquee) SynchronizationContext.Current!.Post(_ => page.Buttons[pages.Count == 1 && !taken ? 1 : 0].PerformClick(), null);
        });
        if (brought)
        {
            // The main window still needs to post to this thread after the dialog closes.
            var delivered = false;
            new WindowsFormsSynchronizationContext().Post(_ => delivered = true, null);
            Application.DoEvents();
            if (!delivered) return 1;
        }
        return brought == taken && pages.Count == (taken ? 3 : 1) && pages[^1].Contains(into!.Folder) ? 0 : 1;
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
            // The window's Open Folder shortcut goes straight to the system dialog.
            await view.ExecuteScriptAsync("window.dispatchEvent(new KeyboardEvent('keydown', {key:'o', ctrlKey:true, cancelable:true}))").WaitAsync(until);
            await shown.Task.WaitAsync(until);
        }
        finally { UnhookWinEvent(hook); GC.KeepAlive(observe); }
    }

    [Fact]
    public async Task A_second_desktop_restores_the_minimized_reader_and_both_quit()
    {
        await Seed();
        var assembly = typeof(WindowTests).Assembly.Location;
        using var first = Start("dotnet", assembly, "first");
        try
        {
            Assert.Equal("minimized", await first.StandardOutput.ReadLineAsync(bound.Token));
            Assert.True(Directory.Exists(Path.Combine(home.Folder, "webview2")));
            using var second = Start("dotnet", assembly, "second");
            await Passed(second);
            await Passed(first);
            Assert.True(File.Exists(Path.Combine(home.Folder, "window-state.json")));
        }
        finally { await End(first); }
    }

    // A real Shenora message loop in each process. Only the first may reach a form.
    // The compiler's entry point for async Main does not inherit STAThread.
    static async Task<int> Main(string[] args)
    {
        // One hang guard inside the parent's bound. Both the form and its browser must exit.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(38));
        var closed = new TaskCompletionSource<(int Code, Process? Browser)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ui = new Thread(() =>
        {
            try { closed.SetResult(RunWindow(args)); }
            catch (Exception error) { closed.SetException(error); }
        }) { IsBackground = true };
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        var (code, browser) = await closed.Task.WaitAsync(deadline.Token);
        if (browser is null) return code;
        using (browser)
        {
            try { await browser.WaitForExitAsync(deadline.Token); }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { await End(browser); return 3; }
        }
        return code;
    }

    static (int, Process?) RunWindow(string[] args)
    {
        var machine = new Machine();
        var profile = machine.Profile();
        if (!profile.Folder.StartsWith(Path.Combine(Root(), "_fixtures") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return (2, null);
        if (args is ["bring" or "later"]) return (Bring(profile.Folder, args is ["bring"]), null);
        bool verified = false, opened = false, reported = false;
        Process? browser = null;
        // An article asks for its next page by itself, code as the reader comes near the end.
        var calendar = Hal.FilePath.Parse("/work/garden/calendar." + (args is ["previous"] ? "ics" : "md"));
        var missing = args is ["runtime" or "page" or "script"] ? Without(args[0], profile.Folder) : null;
        if (args is ["development"])
        {
            Environment.SetEnvironmentVariable("DOTNET_ENVIRONMENT", "Development");
            // Whatever this machine serves on the page's own port, nothing answers here.
            Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "--host-resolver-rules=\"MAP localhost:3920 127.0.0.1:1\"");
        }
        if (args is not ["fault"] && missing is null) Application.Idle += Inspect;
        else if (missing is null)
        {
            machine.Files.CreateFolder(profile.Path);
            var (held, _) = machine.Files.TryHoldAsync(profile.Path / "host.lock", new Dictionary<string, string>()).AsTask().GetAwaiter().GetResult();
            GC.KeepAlive(held);
        }
        if (args is ["inspect" or "previous"])
        {
            var folder = Hal.FilePath.Parse("/work/garden");
            machine.Programs.Register("git", machine.Programs.HashObject);
            machine.Files.CreateFolder(folder);
            Write('a');
        }
        try { Program.Run(profile, machine.Host(profile), args, Created); }
        catch (Exception error) when (args is ["fault"])
        {
            reported = error is IOException && error.Message.Contains($"pid {Environment.ProcessId}");
            if (!reported) Console.WriteLine(error);
        }
        catch (Exception error) when (missing is not null)
        {
            var told = ViewsModule.Describe(error);
            Console.WriteLine(told);
            reported = told.Contains(missing);
        }
        if (missing is not null) return (reported ? 0 : 4, browser);
        if (args is ["fault"]) return (reported && browser is not null ? 0 : 4, browser);
        return (args is ["second"] ? opened ? 1 : 0 : verified && browser is not null ? 0 : 1, browser);

        // More than one page of lines, all of one letter.
        void Write(char letter) => machine.Files.WriteWholeAsync(calendar,
            System.Text.Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(new string(letter, 7) + "\n", 10000)))).GetAwaiter().GetResult();

        // Host failure can close the form before Application.Idle first runs. Subscribe before Load.
        void Created(MainForm form)
        {
            opened = true;
            var view = form.Controls.OfType<WebView2>().Single();
            view.CoreWebView2InitializationCompleted += (_, e) =>
            {
                if (!e.IsSuccess) return;
                browser = Process.GetProcessById((int)view.CoreWebView2.BrowserProcessId);
                _ = browser.SafeHandle;   // keep this process across form disposal, even if its id is reused
            };
        }

        async void Inspect(object? sender, EventArgs e)
        {
            if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } form) return;
            Application.Idle -= Inspect;
            if (args is not ["first" or "save" or "picker" or "inspect" or "previous" or "development"]) { form.Close(); return; }
            using var until = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var view = form.Controls.OfType<WebView2>().Single();
            var loaded = new TaskCompletionSource();
            view.NavigationCompleted += (_, e) => { if (e.IsSuccess) loaded.TrySetResult(); };
            if (view.CoreWebView2?.Source.StartsWith("https://daoris.page/", StringComparison.Ordinal) == true)
                loaded.TrySetResult();
            const string drawn = """
                function check() {
                  if (!document.querySelector('[data-pane=start] [data-row]')?.innerText.includes('Plant bulbs')) return;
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
                var visible = new TaskCompletionSource();
                core.DocumentTitleChanged += (_, _) => { if (core.DocumentTitle == "drawn") visible.TrySetResult(); };
                await view.ExecuteScriptAsync(drawn).WaitAsync(until.Token);
                await visible.Task.WaitAsync(until.Token);
                if (args is ["development"])
                {
                    verified = true;
                    return;
                }
                if (args is ["save"])
                {
                    var file = Path.Combine(profile.Folder, "notice.txt");
                    var saved = new TaskCompletionSource<CoreWebView2DownloadState>(TaskCreationOptions.RunContinuationsAsynchronously);
                    core.DownloadStarting += (_, e) =>
                    {
                        e.ResultFilePath = file;
                        e.Handled = true;
                        var download = e.DownloadOperation;
                        download.StateChanged += (_, _) =>
                        {
                            if (download.State != CoreWebView2DownloadState.InProgress)
                                saved.TrySetResult(download.State);
                        };
                    };
                    await view.ExecuteScriptAsync("""
                        const a = document.createElement('a');
                        a.download = 'notice.txt';
                        a.href = 'data:text/plain;charset=utf-8,' + encodeURIComponent('风铃湾 09:20');
                        a.click();
                        """).WaitAsync(until.Token);
                    Assert.Equal(CoreWebView2DownloadState.Completed, await saved.Task.WaitAsync(until.Token));
                    Assert.Equal("风铃湾 09:20", File.ReadAllText(file));
                    verified = true;
                    return;
                }
                if (args is ["inspect" or "previous"])
                {
                    Task<string> Script(string js) => view.ExecuteScriptAsync(js).WaitAsync(until.Token);
                    async Task Wait(string condition)
                    {
                        Console.WriteLine("Waiting for " + condition);
                        var expression = $$"""
                            new Promise(resolve => {
                              const check = () => { if ({{condition}}) { observer.disconnect(); resolve(true); } };
                              const observer = new MutationObserver(check);
                              observer.observe(document, { childList: true, subtree: true, attributes: true, characterData: true });
                              check();
                            })
                            """;
                        var result = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                            JsonSerializer.Serialize(new { expression, awaitPromise = true })).WaitAsync(until.Token);
                        Assert.True(JsonElement.Parse(result).GetProperty("result").GetProperty("value").GetBoolean());
                    }
                    async Task Key(string key, int windowsVirtualKeyCode, int modifiers = 0)
                    {
                        foreach (var type in new[] { "keyDown", "keyUp" })
                            await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent",
                                JsonSerializer.Serialize(new { type, key, windowsVirtualKeyCode, modifiers,
                                    text = type == "keyDown" && key == "Enter" ? "\r" : "" })).WaitAsync(until.Token);
                    }
                    const string trigger = "document.querySelector('[data-command=inspect]')";
                    await Script("document.querySelector('[data-pane=start] [data-row]').click()");
                    await Wait(trigger);
                    await Script(trigger + ".focus()");
                    await Key("E", 69, 10);
                    const string controls = "[...document.querySelectorAll('#inspector *')].filter(el => el.tabIndex >= 0)";
                    var file = controls + $".find(b => b.innerText === '{calendar.Name}')";
                    const string output = "[...document.querySelectorAll('#inspector [role=region][aria-label=\"calendar.md\"], #inspector [role=gridcell]')].map(part => part.textContent).join('')";
                    const string kept = "document.querySelector('#inspector').contains(document.activeElement) || document.activeElement.outerHTML.slice(0, 220)";
                    await Wait(file);
                    await Script(file + ".focus()");
                    await Key("Enter", 13);
                    await Wait(output + ".startsWith('aaa')");
                    if (args is ["previous"])
                    {
                        const string alert = "document.querySelector('#inspector [role=alert]')";
                        foreach (var (old, now) in new[] { ('a', 'b'), ('b', 'c') })
                        {
                            Write(now);
                            // The next page belongs to the old version. It is refused, and nothing reads the file again until the person does.
                            await Script("document.querySelector('#inspector [role=grid]').focus()");
                            await Key("End", 35);
                            await Wait($"{alert}?.querySelector('button') && /^{old}+$/.test({output})");
                            await Script(alert + ".querySelector('button').focus()");
                            // Trying again reads the new version. So does coming back to the window, which takes the focused button away.
                            if (now is 'b') await Key("Enter", 13);
                            else await Script("window.dispatchEvent(new Event('focus'))");
                            await Wait($"!{alert} && /^{now}+$/.test({output})");
                            Assert.Equal("true", await Script(kept));
                        }
                    }
                    Assert.Equal("true", await Script(kept));
                    if (args is ["previous"]) await Script("document.activeElement.blur()");
                    await Key("Escape", 27);
                    await Wait("!document.querySelector('#inspector')");
                    Assert.Equal("true", await Script("document.activeElement === " + trigger));
                    verified = true;
                    return;
                }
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
            catch (Exception error) { Console.WriteLine(error); }
            finally { form.Close(); }
        }
    }
}
