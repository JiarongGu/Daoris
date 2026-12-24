using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace Daoris.Hal.Wsl;

/// <summary>The Linux distributions beside Windows, each a site by its registration, whatever its current name. All of it goes through
/// `wsl.exe -d name --exec`: that form hands every argument on as given, where `--` expands `$name` in them. The choice of login shell and that
/// form follow Orca (wsl-login-shell-command.ts, MIT, see THIRD-PARTY-NOTICES.md).
///
/// No job of Windows holds what runs in a distribution, and ending `wsl.exe` sends the first program there a hangup and no more. So each start carries
/// a mark in its environment, which everything it starts inherits. The shell above the program ends what carries it (<see cref="Hold"/>), and Daoris
/// looks for the mark itself where that shell cannot have (<see cref="Left"/>).</summary>
/// <param name="run">Starts a program of Windows, `wsl.exe` here. Whoever composes this keeps how that is done.</param>
/// <param name="program">`wsl.exe`, by <see cref="Program"/> or a stand-in's name.</param>
/// <param name="registered">The distributions by registration and own name, read at every use since a person can rename one.</param>
/// <param name="mapped">The letters Windows has for shares, read with each reading of a site.</param>
public sealed partial class WslSites(Func<StartSpec, StartResult> run, TimeProvider clock, string program, Func<IReadOnlyList<Site>> registered,
    Func<IReadOnlyList<MappedDrive>> mapped) : ISites
{
    const string Prefix = "wsl:", MarkName = "DAORIS_TREE", Carried = "DAORIS_ENV_";
    /// <summary>A distribution that is stopped takes seconds to start, and its owner's shell can take as long again.</summary>
    static readonly TimeSpan Opening = TimeSpan.FromMinutes(1), Asking = TimeSpan.FromSeconds(15);
    /// <summary>The programs of a group end together and are told apart by milliseconds.</summary>
    static readonly TimeSpan Gathering = TimeSpan.FromMilliseconds(20);
    const int Most = 200;   // marks in one look, well inside the 32767 characters of a command line
    internal static readonly FilePath SystemFolder = FilePath.Parse(Environment.SystemDirectory.Replace('\\', '/'));

    /// <summary>The installed one where there is one. The `wsl.exe` of Windows only finds it by this key and starts it, a second process for every start.</summary>
    public static string Program { get; } = Installed() ?? Path.Combine(Environment.SystemDirectory, "wsl.exe");

    static string? Installed()
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var msi = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Lxss\MSI");
        return msi?.GetValue("InstallLocation") is string { Length: > 0 } folder && Path.Combine(folder, "wsl.exe") is var file && File.Exists(file) ? file : null;
    }

    readonly Lock gate = new();
    readonly Dictionary<(string Id, string Name), Task<SiteResult>> read = [];
    readonly HashSet<(string Id, string Name)> holding = [];
    readonly Dictionary<string, Look> looks = [];   // the last one of each distribution
    readonly HashSet<string> owed = [];             // marks whose end failed

    public string Here => "Windows";

    // Docker Desktop keeps its engine in distributions of its own, which have no owner's shell or home. Orca offers them to nobody either.
    public IReadOnlyList<Site> List() => [.. registered().Where(site => !site.Name.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase))
        .Select(site => site with { Name = $"WSL: {site.Name}" })];

    // Orca's wsl-distro-registry-id.ts uses the registration id across renames. Another installation can reuse a name.
    public static IReadOnlyList<Site> Registered()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Program)) return [];
        using var lxss = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        if (lxss is null) return [];
        var preferred = lxss.GetValue("DefaultDistribution") as string;
        var sites = new List<Site>();
        foreach (var id in lxss.GetSubKeyNames().OrderByDescending(id => string.Equals(id, preferred, StringComparison.OrdinalIgnoreCase)))
        {
            using var entry = lxss.OpenSubKey(id);
            if (entry?.GetValue("DistributionName") is string { Length: > 0 } name && entry.GetValue("State") is null or 1)
                sites.Add(new Site(Prefix + id.Trim('{', '}').ToLowerInvariant(), name));
        }
        return sites;
    }

    string? Distribution(string id) => registered().FirstOrDefault(site => site.Id == id)?.Name;

    public Task<SiteResult> OpenAsync(string id, bool again, CancellationToken cancel)
    {
        if (Distribution(id) is not { } name)
            return Task.FromResult<SiteResult>(new SiteResult.NotRead(SiteFailure.Missing, $"'{id}' is not registered on this computer"));
        Task<SiteResult> reading;
        lock (gate)
        {
            // A reading under way answers whoever asks meanwhile.
            if (read.TryGetValue((id, name), out var kept) && (!kept.IsCompleted || !again && kept is { IsCompletedSuccessfully: true, Result: SiteResult.Read })) reading = kept;
            else read[(id, name)] = reading = Task.Run(() => ReadAsync(id, name));
        }
        return reading.WaitAsync(cancel);
    }

    async Task<SiteResult> ReadAsync(string id, string name)
    {
        var fence = $"daoris-{Guid.NewGuid():N}";
        var mark = NewMark();
        var left = new Left(this, name, mark, holds: true);
        try
        {
            Said said = null!;
            Reading? found = null;
            var answer = "";
            // An owner's shell can fail to reach the command it was given. A plain one still reads their profile.
            foreach (var shell in new[] { "login", "plain" })
            {
                said = await AskAsync(Exec(name, [Probe, "daoris", fence, shell]), Opening, mark).ConfigureAwait(false);
                answer = Encoding.UTF8.GetString(said.Output);
                if ((found = Reading.Of(answer, fence, name, mapped())) is not null) break;
            }
            if (found is null)   // an environment that came holds a person's secrets, so it is not repeated
                return new SiteResult.NotRead(SiteFailure.Unreadable, answer.Contains(fence, StringComparison.Ordinal)
                    ? $"the shell of '{name}' names no home or no search path" : said.Why($"'{name}' gave no environment"));
            left.Ended(said.Code, killed: false);
            string[] failed;
            lock (gate)
            {
                if (found.Holds) holding.Add((id, name));
                else holding.Remove((id, name));
                failed = [.. found.Marks.Where(owed.Contains)];
            }
            foreach (var one in failed) _ = EndAsync(name, one, runs: true);
            string[] gone = [.. found.Marks.Select(Owner).OfType<string>().Distinct().Where(Gone)];
            if (gone.Length > 0 && await SweepAsync(name, gone).ConfigureAwait(false) is { } still) throw Remains(name, still);
            return new SiteResult.Read(found.Site);
        }
        catch (TimeoutException)
        {
            _ = left.EndAsync();
            return new SiteResult.NotRead(SiteFailure.Unreadable, $"'{name}' did not answer within {Opening.TotalSeconds:0} seconds");
        }
        catch (Exception e) when (e is IOException or Win32Exception)
        {
            return new SiteResult.NotRead(SiteFailure.Unreadable, e.Message);
        }
    }

    /// <summary>What `wsl.exe` is started with for a start at a site, and what may be left there, or why the site cannot carry it.</summary>
    internal (StartSpec? Command, Left? Left, StartResult.NotStarted? Refused) For(string site, StartSpec spec)
    {
        static (StartSpec?, Left?, StartResult.NotStarted?) No(StartFailure why, string detail) => (null, null, new(why, detail));
        if (Distribution(site) is not { } name) return No(StartFailure.NotFound, $"'{site}' is not registered on this computer");
        if (!spec.WorkingFolder.Text.StartsWith('/') || spec.WorkingFolder.Text.StartsWith("//", StringComparison.Ordinal))
            return No(StartFailure.NoWorkingFolder, $"'{spec.WorkingFolder}' is no folder of '{name}'");
        if (spec.Environment.Keys.FirstOrDefault(key => !IsName(key)) is { } odd)
            return No(StartFailure.Unrepresentable, $"a shell of '{name}' cannot carry the variable name '{odd}'");
        var mark = NewMark();
        bool holds;
        lock (gate) holds = holding.Contains((site, name)) && !spec.Program.Contains('=');   // `env` would take that for a variable
        var command = Command(Exec(name, [holds ? Hold : Launch, "daoris", spec.WorkingFolder.Text, .. spec.Arguments.Prepend(spec.Program).Select(given => "=" + given)]),
            [$"{MarkName}={mark}", .. spec.Environment.Select(v => $"{v.Key}={v.Value}")]);
        return (command, new(this, name, mark, holds), null);
    }

    static bool IsName(string name) => name.Length > 0 && !char.IsAsciiDigit(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    // Adapted from Orca's buildWslExecArgs. See THIRD-PARTY-NOTICES.md.
    internal static string[] Exec(string name, string[] script) => ["-d", name, "--exec", "/bin/sh", "-c", .. script];

    /// <summary>`wsl.exe` runs as Daoris does. Of its environment only what WSLENV names crosses over, so what a program there is given travels
    /// under names of Daoris's own, off the command line, and <see cref="Launch"/> gives each its real name.</summary>
    StartSpec Command(string[] arguments, string[] variables)
    {
        var environment = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.OrdinalIgnoreCase);
        environment["WSL_UTF8"] = "1";
        environment["WSLENV"] = string.Join(':', variables.Select((_, at) => $"{Carried}{at}/u"));
        for (var at = 0; at < variables.Length; at++) environment[$"{Carried}{at}"] = variables[at];
        return new(program, arguments, environment, SystemFolder);
    }

    sealed record Said(int Code, byte[] Output, byte[] Error)
    {
        /// <summary>What `wsl.exe` itself says, on either stream. An older one writes UTF-16 whatever it is asked, which holds a zero wherever a line
        /// ends, and UTF-8 never does.</summary>
        public string Own => (Text(Output) + "\n" + Text(Error)).Trim();
        public string Why(string otherwise) => Own.Replace("\0", "") is { Length: > 0 } said ? said.Length > 600 ? said[..600] : said : $"{otherwise} (code {Code})";
        static string Text(byte[] bytes) => (bytes.Contains((byte)0) ? Encoding.Unicode : Encoding.UTF8).GetString(bytes);
    }

    async Task<Said> AskAsync(string[] arguments, TimeSpan within, string? mark = null)
    {
        var started = run(Command(arguments, mark is null ? [] : [$"{MarkName}={mark}"]));
        if (started is not StartResult.Started { Tree: var tree }) throw new IOException(((StartResult.NotStarted)started).Detail);
        await using var ending = tree.ConfigureAwait(false);
        await tree.Input.DisposeAsync().ConfigureAwait(false);
        using var bound = new CancellationTokenSource(within, clock);
        using MemoryStream output = new(), error = new();
        try
        {
            await Task.WhenAll(tree.Output.CopyToAsync(output, bound.Token), tree.Error.CopyToAsync(error, bound.Token)).ConfigureAwait(false);
            var exit = await tree.Exited.WaitAsync(bound.Token).ConfigureAwait(false);
            return new(exit.Code, output.ToArray(), error.ToArray());
        }
        catch (OperationCanceledException) when (bound.IsCancellationRequested)
        {
            throw new TimeoutException($"wsl.exe did not answer within {within.TotalSeconds:0} seconds");
        }
    }

    // A command to a stopped distribution starts it, so what ends programs asks first.
    async Task<bool> RunningAsync(string name) =>
        (await AskAsync(["--list", "--running", "--quiet"], Asking).ConfigureAwait(false)).Own.Split('\n').Any(line => line.Trim() == name);

    /// <summary>One look in a distribution for what ended starts left. What ends while one is under way shares the next.</summary>
    sealed class Look
    {
        public readonly HashSet<string> Marks = [];
        public bool Runs, Began;
        public Task<Said?> Done = null!;
    }

    /// <param name="runs">The distribution runs, as far as anyone can know: it answered just now, or its `wsl.exe` ran until Daoris ended it.</param>
    async Task EndAsync(string name, string mark, bool runs)
    {
        Look look;
        lock (gate)
        {
            if (!looks.TryGetValue(name, out look!) || look.Began || look.Marks.Count == Most)
            {
                Task before = look?.Done ?? Task.CompletedTask;
                var next = looks[name] = look = new();
                next.Done = Task.Run(() => LookAsync(name, next, before));
            }
            look.Marks.Add(mark);
            look.Runs |= runs;
        }
        try
        {
            var still = await look.Done.ConfigureAwait(false);
            // Another's that stays is no failure of this one.
            if (still is not null && (still.Own.Contains(mark, StringComparison.Ordinal) || !still.Own.Contains(MarkName, StringComparison.Ordinal))) throw Remains(name, still);
            lock (gate) owed.Remove(mark);
        }
        catch
        {
            lock (gate) owed.Add(mark);
            throw;
        }
    }

    async Task<Said?> LookAsync(string name, Look look, Task before)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Task.Delay(Gathering, clock).ConfigureAwait(false);
        string[] marks;
        lock (gate) (look.Began, marks) = (true, [.. look.Marks]);
        var runs = look.Runs && before.IsCompletedSuccessfully;   // what did not answer the last look may have stopped since
        return runs || await RunningAsync(name).ConfigureAwait(false) ? await SweepAsync(name, marks).ConfigureAwait(false) : null;
    }

    /// <summary>What was said where something stays, or none.</summary>
    async Task<Said?> SweepAsync(string name, string[] marks)
    {
        var said = await AskAsync(Exec(name, [Sweep, "daoris", string.Join('\n', marks.Select(mark => $"{MarkName}={mark}")), "KILL"]), Asking).ConfigureAwait(false);
        return said.Code != 0 && await RunningAsync(name).ConfigureAwait(false) ? said : null;
    }

    static IOException Remains(string name, Said said) => new($"what Daoris started in '{name}' could not be ended: {said.Why("it still runs")}");

    static readonly string Us = $"{Environment.ProcessId}.{Started(Environment.ProcessId)}.";
    static string NewMark() => $"{Us}{Guid.NewGuid():N}";

    static string Started(int id)
    {
        using var process = Process.GetProcessById(id);
        return process.StartTime.ToFileTimeUtc().ToString(CultureInfo.InvariantCulture);
    }

    // The part of a mark that names the Daoris it came from: its process and when that began, since an id is used again.
    static string? Owner(string mark) => mark.Split('.') is [var id, var began, _] ? $"{id}.{began}." : null;

    static bool Gone(string owner)
    {
        if (owner == Us || owner.Split('.') is not [var id, var began, _] || !int.TryParse(id, out var process)) return false;
        try { return Started(process) != began; }
        catch (ArgumentException) { return true; }   // nothing runs under the id
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }   // another person's, or ending now
    }

    /// <summary>What one start may leave running in its distribution. Its end is looked for once, and again only where that failed.</summary>
    internal sealed class Left
    {
        readonly WslSites wsl;
        readonly string distribution, mark;
        readonly bool holds;
        readonly Lock gate = new();
        Task? ending;

        internal Left(WslSites wsl, string distribution, string mark, bool holds) =>
            (this.wsl, this.distribution, this.mark, this.holds) = (wsl, distribution, mark, holds);

        /// <summary>Nothing is left, as far as this start goes.</summary>
        public bool Over
        {
            get { lock (gate) return ending is { IsCompletedSuccessfully: true }; }
        }

        /// <summary>Its `wsl.exe` ended with this code, or was ended by Daoris. The shell that stayed above the program gives a code only once it has looked,
        /// and a shell that was killed comes as its signal's number. 1 is also a `wsl.exe` ended by another's hand, whose hangup has the shell look.</summary>
        public void Ended(int code, bool killed)
        {
            lock (gate) ending ??= !killed && holds && code is 0 or 1 or > 64 and < 256 ? Task.CompletedTask : wsl.EndAsync(distribution, mark, runs: killed);
        }

        public Task EndAsync()
        {
            lock (gate)
            {
                if (ending is null or { IsFaulted: true }) ending = wsl.EndAsync(distribution, mark, runs: false);
                return ending;
            }
        }

        /// <summary>Asks each of them to end, as a terminal that closes does.</summary>
        public async Task AskAsync()
        {
            try { await wsl.AskAsync(Exec(distribution, [Sweep, "daoris", $"{MarkName}={mark}", "TERM"]), Asking).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException or TimeoutException or Win32Exception) { }   // a courtesy: its end comes either way
        }
    }
}
