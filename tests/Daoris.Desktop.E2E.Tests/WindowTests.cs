using System.Diagnostics;
using System.Runtime.InteropServices;
using Daoris.Desktop.Tests;
using Daoris.Host;
using Microsoft.Web.WebView2.WinForms;
using Xunit;

namespace Daoris.Desktop.E2E.Tests;

public sealed class WindowTests : DesktopFixture
{
    [Fact]
    public async Task The_session_shortcut_opens_a_local_file_and_escape_restores_the_trigger()
    {
        await Seed();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "inspect");
        await Passed(child);
    }

    [Fact]
    public async Task A_failed_host_closes_the_form_and_reaches_the_native_caller_without_a_form_dialog()
    {
        using var held = File.Open(Path.Combine(home.Folder, "host.lock"), FileMode.Create, FileAccess.Write, FileShare.Read);
        held.Write(System.Text.Encoding.UTF8.GetBytes(Environment.ProcessId.ToString()));
        held.Flush();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "fault");
        await Passed(child);
    }

    [Fact]
    public async Task Quitting_with_the_native_folder_picker_open_ends_the_desktop_and_browser()
    {
        await Seed();
        using var child = Start("dotnet", typeof(WindowTests).Assembly.Location, "picker");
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
        var assembly = typeof(WindowTests).Assembly.Location;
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
        var profile = Home.Resolve();
        if (!profile.Folder.StartsWith(Path.Combine(Root(), "_fixtures") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return (2, null);
        bool verified = false, opened = false, reported = false;
        Process? browser = null;
        if (args is not ["fault"]) Application.Idle += Inspect;
        var machine = new Machine();
        if (args is ["inspect"])
        {
            var folder = Hal.FilePath.Parse("/work/garden");
            machine.Files.CreateFolder(folder);
            machine.Files.WriteWholeAsync(folder / "calendar.md", "# Autumn"u8.ToArray()).GetAwaiter().GetResult();
        }
        try { Program.Run(profile, machine.Host(profile), args, Created); }
        catch (Exception error) when (args is ["fault"])
        {
            reported = error is IOException && error.Message.Contains("Another host");
            if (!reported) Console.WriteLine(error);
        }
        if (args is ["fault"]) return (reported && browser is not null ? 0 : 4, browser);
        return (args is ["second"] ? opened ? 1 : 0 : verified && browser is not null ? 0 : 1, browser);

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
            if (args is not ["first" or "picker" or "inspect"]) { form.Close(); return; }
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
                var visible = new TaskCompletionSource();
                core.DocumentTitleChanged += (_, _) => { if (core.DocumentTitle == "drawn") visible.TrySetResult(); };
                await view.ExecuteScriptAsync(drawn).WaitAsync(until.Token);
                await visible.Task.WaitAsync(until.Token);
                if (args is ["inspect"])
                {
                    var proof = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    core.DocumentTitleChanged += (_, _) => { if (core.DocumentTitle == "inspected") proof.TrySetResult(); };
                    await view.ExecuteScriptAsync("""
                        (() => {
                          let step = 0;
                          const read = new MutationObserver(() => {
                            const button = document.querySelector('[data-command="inspect"]');
                            if (!button) return;
                            const file = [...document.querySelectorAll('#inspector button')].find(b => b.innerText === 'calendar.md');
                            if (step === 0) {
                              step++;
                              requestAnimationFrame(() => {
                                button.focus();
                                button.dispatchEvent(new KeyboardEvent('keydown', { key: 'e', ctrlKey: true, shiftKey: true, bubbles: true }));
                              });
                            } else if (step === 1 && file) {
                              step++;
                              file.click();
                            } else if (step === 2 && document.querySelector('#inspector pre')?.textContent === '# Autumn') {
                              step++;
                              document.querySelector('#inspector').dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
                            } else if (step === 3 && !document.querySelector('#inspector') && document.activeElement === button) {
                              read.disconnect();
                              document.title = 'inspected';
                            }
                          });
                          read.observe(document, { childList: true, subtree: true });
                          document.querySelector('[data-region=session-item]').closest('button').click();
                        })();
                        """).WaitAsync(until.Token);
                    await proof.Task.WaitAsync(until.Token);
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
            finally { form.Close(); }
        }
    }
}
