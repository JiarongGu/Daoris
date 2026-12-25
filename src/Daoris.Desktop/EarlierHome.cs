using System.Collections.Concurrent;
using Daoris.Host;
using Daoris.Views;
using Shenora.Windows;

namespace Daoris.Desktop;

/// <summary>Offers to bring the home of an earlier build along (note 227), in the system's own dialog and before any window, so a person who unpacked a new build needs neither a terminal nor
/// a setting. The import is the Host's own; this asks, shows how far it is and says what became of it.</summary>
static class EarlierHome
{
    /// <summary>What became of it, and by name what the person should know of: made elsewhere, left behind, or not taken back.</summary>
    internal sealed record Outcome(bool Done, string Text, IReadOnlyList<string> Named);

    internal static async Task<Outcome> ImportAsync(HostRuntime host, Home into, Catalogue words, Action<string> told, CancellationToken quit)
    {
        var remains = new ConcurrentQueue<string>();
        void Said(Words line)
        {
            // All else it says on the way is how far it is.
            if (line.Key is "import.remains" or "import.unfinished") remains.Enqueue(words.Say(line));
            else told(words.Say(line));
        }
        try
        {
            string[] account = [.. (await host.ImportAsync(into, words, Said, quit).ConfigureAwait(false)).Select(words.Say)];
            return new(true, $"{account[0]}\n\n{account[^1]}", account[1..^1]);
        }
        catch (OperationCanceledException) when (quit.IsCancellationRequested) { return new(false, "", [.. remains]); }
        catch (Exception e) { return new(false, words.Describe(e), [.. remains]); }
    }

    /// <summary>Whether it is there now and the person wants it open.</summary>
    internal static bool Bring(HostRuntime host, Home earlier, Home into, Action<TaskDialogPage>? shown = null)
    {
        // As the window's own start would, which finds it done.
        WinFormsBootstrap.Initialize(new() { ApplicationName = "Daoris" });
        var words = new Catalogue();
        var places = new Dictionary<string, string> { ["earlier"] = earlier.Folder, ["home"] = into.Folder };
        string Say(string key) => words.Say(new(key, places));
        TaskDialogPage Page(string heading, string text, params TaskDialogButton[] buttons)
        {
            var page = new TaskDialogPage { Caption = "Daoris", Heading = Say(heading), Text = text, SizeToContent = true };
            foreach (var button in buttons) page.Buttons.Add(button);
            page.Created += (_, _) => shown?.Invoke(page);
            return page;
        }

        using var stop = new CancellationTokenSource();
        TaskDialogButton start = new(Say("import.start"), allowCloseDialog: false), halt = new(Say("import.stop"), allowCloseDialog: false), open = new(Say("import.open"));
        var offer = Page("import.offer", Say("import.offerText"), start, new(Say("import.later")));
        offer.AllowCancel = true;
        var running = Page("import.running", Say("import.files"), halt);
        running.ProgressBar = new(TaskDialogProgressBarState.Marquee);
        start.Click += (_, _) => offer.Navigate(running);
        halt.Click += (_, _) => { halt.Enabled = false; stop.Cancel(); };
        running.Created += async (_, _) =>
        {
            var progress = new Progress<string>(line => running.Text = line);
            // Much of the copying runs on the thread that asks for it.
            var outcome = await Task.Run(() => ImportAsync(host, into, words, ((IProgress<string>)progress).Report, stop.Token));
            var end = Page(outcome.Done ? "import.brought" : "import.failed", outcome.Text, outcome.Done ? open : new(Say("import.close")));
            end.Icon = outcome.Done ? TaskDialogIcon.Information : TaskDialogIcon.Warning;
            // A dialog does not scroll. The new folder keeps the whole account, and what could not be taken back is told nowhere else.
            var most = outcome.Done ? 12 : int.MaxValue;
            if (outcome.Named.Count > 0) end.Expander = new(string.Join('\n', outcome.Named.Take(most)) + (outcome.Named.Count > most ? "\n…" : "")) { Expanded = true };
            running.Navigate(end);
        };

        // The dialog has a message loop but brings no way back to its thread.
        var before = SynchronizationContext.Current;
        // WinForms owns the thread's shared marshaling window. Disposing the context here would
        // destroy it before the main window receives its first continuation.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try { return TaskDialog.ShowDialog(offer, TaskDialogStartupLocation.CenterScreen) == open; }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }
}
