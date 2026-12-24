using System.Text;
using Daoris.Hal.Protocol;

namespace Daoris.Repositories;

/// <summary>A program the repository declares did not do its part: it cannot start as it is declared, it failed, or it ran out of time. The message has the
/// command and the end of what it said.</summary>
public sealed class DeclaredFailure(string message) : IOException(message);

/// <summary>One Git at a time, started by Hal in a folder the caller names, with the variables and settings every Git of Daoris's own gets.</summary>
/// <param name="handed">The person's environment. Git takes its search path alone, a program the repository declares all of it.</param>
/// <param name="settings">What else every Git is told about a folder, by its setting and the file that holds it. The owner of a checkout knows.</param>
/// <param name="most">How much a command may say whole, none for a service that needs all of it.</param>
/// <param name="nativeSite">The site whose own files a folder is among, by the folder's resolved name. What works on such files runs there.</param>
public sealed class GitPrograms(ProgramCalls programs, ProgramEnvironment? handed, Func<string, (string Key, string File)?>? settings = null, int? most = null,
    Func<string, string?>? nativeSite = null)
{
    const int Listing = 32 << 20, Diagnostics = 64 << 10, Ending = 16 << 10, EndingLines = 40;
    static readonly Dictionary<string, string> Quiet = new() { ["GIT_TERMINAL_PROMPT"] = "0", ["GIT_NO_LAZY_FETCH"] = "1" };
    readonly ProgramPipes whole = new() { Most = most, MostError = most };
    readonly Dictionary<string, ProgramEnvironment> systems = [];
    readonly Dictionary<string, string[]> filters = [];
    GitPrograms? onFiles;
    bool? links;
    bool ThereToo { get; init; }

    internal HalClient Hal => programs.Hal;
    internal DateTimeOffset Deadline => programs.Deadline;

    /// <summary>The same Git for the files checked out in a folder and their index, run by the system that keeps them. Through a share another system writes no
    /// script that runs and no link, and reads each it finds as changed. References and history are the same from either, and stay with this one.</summary>
    internal GitPrograms OnFiles => onFiles ??= nativeSite is null || ThereToo ? this : new(programs, handed, settings, most, nativeSite) { ThereToo = true };

    string? SiteOf(string root) => nativeSite?.Invoke(root);

    /// <summary>Whether another system on this machine keeps the files of this folder. One without a Git is refused, before anything is made there.</summary>
    public async Task<bool> KeptElsewhereAsync(string folder, CancellationToken ct)
    {
        if (nativeSite is null || SiteOf(await GitRoot.ResolveAsync(Hal, folder, Deadline, ct)) is not { } site) return false;
        await OnFiles.FiltersAsync(site, await SystemAsync(site, ct), ct);
        return true;
    }

    // Git reads only the Git variables set here; a program the repository declares takes the person's whole environment, at a site its owner's there.
    async Task<ProgramEnvironment> SystemAsync(string? site, CancellationToken ct) => systems.TryGetValue(site ?? "", out var known) ? known
        : systems[site ?? ""] = (await Hal.EnvironmentAsync(Deadline, ct, site)).Required().Except("GIT_");

    /// <summary>The filters a file passes on its way in and out, as LFS is one. Git for Windows has them for its whole system. At a site a person sets them for
    /// themselves, so these alone of their own settings are read there, once. That also says whether the site has a Git.</summary>
    async Task<string[]> FiltersAsync(string site, ProgramEnvironment system, CancellationToken ct)
    {
        if (filters.TryGetValue(site, out var known)) return known;
        string[] ask = ["config", "--global", "--null", "--get-regexp", @"^filter\."];
        var said = await programs.RunAsync("git", ask, "/", system.Start(Quiet), whole, ct, site);
        if (said.Code == 127) throw new IOException($"{system.Site!.Called} keeps these files and has no Git. Install Git there.");
        if (said.Code is not (0 or 1)) throw Failed("git", ask, said.Code, said.Error);
        return filters[site] = [.. said.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry.Split('\n', 2))
            .SelectMany(set => new[] { "-c", set.Length == 2 ? $"{set[0]}={set[1]}" : set[0] })];
    }

    /// <summary>Whether this system's Git writes a repository's links as links where the repository says nothing of it. It was so set up, or not.</summary>
    public async Task<bool> WritesLinksAsync(string folder, CancellationToken ct) =>
        links ??= await AnswerAsync(folder, ct, "config", "--type=bool", "core.symlinks") is (0, "true");

    internal async Task<string> TextAsync(string folder, CancellationToken ct, params string[] args) => (await RunAsync(folder, args, ct)).Output;

    /// <summary>Its exit says yes or no.</summary>
    internal async Task<bool> MatchesAsync(string folder, CancellationToken ct, params string[] args) => (await RunAsync(folder, args, ct, answers: true)).Code == 0;

    /// <summary>An exit of one is an answer, given beside what it said.</summary>
    internal async Task<(int Code, string Output)> AnswerAsync(string folder, CancellationToken ct, params string[] args)
    {
        var said = await RunAsync(folder, args, ct, answers: true);
        return (said.Code, said.Output);
    }

    internal Task EntriesAsync(string folder, Action<string> entry, CancellationToken ct, params string[] args) =>
        EntriesAsync(folder, entry, default, false, ct, args);

    internal Task EntriesAsync(string folder, Action<string> entry, ReadOnlyMemory<byte> input, bool answers, CancellationToken ct, params string[] args) =>
        RunAsync(folder, args, ct, whole with { Entry = entry, Most = Listing, Input = input }, answers);

    internal Task<byte[]> BytesAsync(string folder, int limit, CancellationToken ct, params string[] args) => BytesAsync(folder, "", limit, ct, args);

    internal async Task<byte[]> BytesAsync(string folder, string input, int limit, CancellationToken ct, params string[] args)
    {
        using var bytes = new MemoryStream();
        await RunAsync(folder, args, ct, whole with { Input = Encoding.UTF8.GetBytes(input), Chunk = chunk => bytes.Write(chunk.Span), Most = limit });
        return bytes.ToArray();
    }

    /// <summary>What a person looks at: a path is a name and never a pattern, and its size is bounded.</summary>
    internal Task ShowAsync(string folder, Action<string>? entry, Action<ReadOnlyMemory<byte>>? chunk, CancellationToken ct, params string[] args) =>
        RunAsync(folder, args, ct, new() { Entry = entry, Chunk = chunk, Most = Listing, MostError = Diagnostics },
            answers: args.Contains("--no-index"), ("GIT_LITERAL_PATHSPECS", "1"));

    internal async Task<string> WithIndexAsync(string folder, string index, CancellationToken ct, params string[] args) =>
        (await RunAsync(folder, args, ct, variables: ("GIT_INDEX_FILE", index))).Output;

    internal Task<string> FeedAsync(string folder, string input, CancellationToken ct, params string[] args) =>
        FeedAsync(folder, Encoding.UTF8.GetBytes(input), ct, args);

    internal async Task<string> FeedAsync(string folder, ReadOnlyMemory<byte> input, CancellationToken ct, params string[] args) =>
        (await RunAsync(folder, args, ct, whole with { Input = input })).Output;

    /// <summary>A program the repository declares, in the person's whole environment, told of its folder so it can ask Git there. It runs on the system that
    /// keeps the folder, whose scripts and tools it names. Only the end of its output is held, for the <see cref="DeclaredFailure"/>.</summary>
    /// <param name="expired">The part of <paramref name="ct"/> that is a limit of time. A program that meets it has failed. One that is withdrawn has not.</param>
    public async Task DeclaredAsync(string folder, string[] argv, CancellationToken ct, CancellationToken expired = default)
    {
        ct.ThrowIfCancellationRequested();
        var root = nativeSite is null ? folder : await GitRoot.ResolveAsync(Hal, folder, Deadline, ct);
        var site = SiteOf(root);
        var system = await SystemAsync(site, ct);
        var given = await GitRoot.ForProgramAsync(Hal, system, folder, system.Start(site is null ? handed?.Variables : null, Quiet), settings?.Invoke(folder), Deadline, ct);
        var (output, error) = (new OutputEnd(Ending), new OutputEnd(Ending));
        var command = string.Join(' ', argv);
        var began = programs.Clock.GetTimestamp();
        int code;
        try
        {
            code = (await programs.RunAsync(argv[0], argv[1..], site is null ? folder : system.Folder(root), given,
                new() { Chunk = output.Add, ErrorChunk = error.Add }, ct, site)).Code;
        }
        catch (HalFault e)
        {
            var why = $"{command} could not start. {e.Message}";
            // These are wrong with the command as it is declared. What else keeps a program from starting can pass.
            throw e.Fault is Fault.NotFound or Fault.NotRunnable or Fault.Denied or Fault.BadName or Fault.Unrepresentable
                ? new DeclaredFailure(why) : new IOException(why, e);
        }
        catch (OperationCanceledException) when (expired.IsCancellationRequested)
        {
            var ran = programs.Clock.GetElapsedTime(began);
            throw Ended($"was still running after {(ran.TotalMinutes < 2 ? $"{(int)ran.TotalSeconds} seconds" : $"{(int)ran.TotalMinutes} minutes")}, when its time was up");
        }
        if (code != 0) throw Ended($"exited {code}");

        DeclaredFailure Ended(string how) => new($"{command} {how}. {OutputEnd.Of(output, error, EndingLines)}".TrimEnd());
    }

    static IOException Failed(string program, string[] args, int code, string why) => new($"{program} {string.Join(' ', args)} exited {code}. {why}");

    async Task<ProgramSaid> RunAsync(string folder, string[] arguments, CancellationToken ct, ProgramPipes? pipes = null, bool answers = false,
        params (string Name, string Value)[] variables)
    {
        ct.ThrowIfCancellationRequested();
        var root = await GitRoot.ResolveAsync(Hal, folder, Deadline, ct);
        var site = ThereToo ? SiteOf(root) : null;
        var system = await SystemAsync(site, ct);
        string[] filtered = site is null ? [] : await FiltersAsync(site, system, ct);
        var env = system.Start(site is not null ? new Dictionary<string, string> { ["GIT_CONFIG_GLOBAL"] = "/dev/null" }
            : handed?.Path is { } path ? new Dictionary<string, string> { ["PATH"] = path } : null, Quiet);
        foreach (var (name, value) in variables) env[name] = name == "GIT_INDEX_FILE" ? system.Folder(value) : value;
        if (arguments[0] is "rev-parse" or "status" or "diff" or "ls-files" or "ls-tree" or "check-ignore" or "check-ref-format" or "merge-base" or "symbolic-ref"
            || arguments is ["worktree", "list", ..]) env["GIT_OPTIONAL_LOCKS"] = "0";
        // A scan's own words decide below whether it was whole, so they come in one language.
        env["LC_ALL"] = "C";
        // Line endings are the repository's and the system's to decide, and in a checkout what every Git is told of it. Only the note that
        // Git will convert them is off, and with it the refusal a strict setting makes of a save.
        string[] given = ["-c", "core.longpaths=true", "-c", "core.fsmonitor=false", "-c", "core.untrackedCache=false", "-c", "core.safecrlf=false",
            .. filtered, .. Told(folder, root, system), .. arguments];
        var said = await programs.RunAsync("git", given, site is null ? folder : system.Folder(root), env, pipes ?? whole, ct, site);
        if (said.Code != 0 && !(answers && said.Code == 1)) throw Failed("git", given, said.Code, said.Error);
        // Even a successful scan can omit a directory. The diagnostic goes with the refusal.
        if (arguments[0] is "status" or "add" or "ls-files" or "diff" or "check-ignore" &&
            string.Join('\n', said.Error.Split('\n').Where(Omits)) is { Length: > 0 } omitted)
            throw new IOException($"Git could not certify a complete result. {omitted.TrimEnd()}");
        return said with { Output = said.Output.TrimEnd('\r', '\n') };
    }

    /// <summary>What a Git that starts or ends up in this folder is told of it, in the names of the system it runs on.</summary>
    internal string[] Told(string folder, string root, ProgramEnvironment? system = null)
    {
        string Named(string path) => system?.Folder(path) ?? path;
        return [.. GitRoot.Trust(Named(root)), .. settings?.Invoke(folder) is { } more ? ["-c", $"{more.Key}={Named(more.File)}"] : Array.Empty<string>()];
    }

    // Git exits zero after passing over what it could not read, or a repository it will not take in. Advice, notes on settings and what a
    // hook or filter prints leave the result whole.
    static bool Omits(string line) =>
        line.StartsWith("error:", StringComparison.Ordinal) || line.StartsWith("fatal:", StringComparison.Ordinal) ||
        line.StartsWith("warning:", StringComparison.Ordinal) && Omissions.Any(line.Contains);

    static readonly string[] Omissions = ["could not", "unable to", "cannot", "failed to", "embedded git repository"];
}
