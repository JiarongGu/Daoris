using System.ComponentModel;
using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>Updates the agents' programs: installs a version into `toolchain/<kind>/<version>/`, starts it for an ACP `initialize` handshake
/// and nothing more (no session, no model turn), and only when the handshake passes switches the record, keeping the version it replaces
/// for a rollback and removing every older one. A failure of the install or the handshake leaves the record as it was and says why.</summary>
public sealed class ToolchainUpdater(Toolchain toolchain, IToolInstaller installer, IProcesses held, TimeProvider clock, TimeSpan? handshakeBound = null)
{
    readonly TimeSpan bound = handshakeBound ?? TimeSpan.FromSeconds(30);
    // One change of a kind at a time (a console `agent update`, a sign-in's install, a rollback): the second waits, then reads the record the first left.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> changing = new();

    async Task<string> OneAtATime(AgentId kind, Func<Task<string>> change, CancellationToken ct)
    {
        var gate = changing.GetOrAdd(kind.Value, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try { return await change(); }
        finally { gate.Release(); }
    }

    static IReadOnlyList<AgentAdapter> Packaged => [.. AgentAdapter.Shipped.Where(a => a.Package is not null)];

    static string Names => string.Join(", ", Packaged.Select(a => a.Id.Value));

    /// <summary>Updates one kind, or every kind that ships as a package when none is named, to the version or else the latest. What each did
    /// is a line; a kind that failed makes the whole call fail with its reason (the others still ran).</summary>
    public async Task<string> UpdateAsync(AgentId? kind, string? version, CancellationToken ct)
    {
        if (kind is null && version is not null) throw new ArgumentException($"a version names one kind of agent: say which ({Names})");
        var adapters = kind is null ? Packaged : [Adapter(kind)];
        var said = new List<string>();
        var failed = new List<string>();
        foreach (var adapter in adapters)
        {
            try { said.Add(await OneAtATime(adapter.Id, () => UpdateOneAsync(adapter, version, ct), ct)); }
            catch (InvalidOperationException e) { failed.Add(e.Message); }
        }
        if (failed.Count > 0) throw new InvalidOperationException(string.Join("\n", failed.Concat(said.Select(s => "(" + s + ")"))));
        return string.Join("\n", said);
    }

    /// <summary>Puts a kind back on the version it kept (every kind that has one when none is named). The previous version shakes hands first, and a
    /// refusal changes nothing. The version it leaves is kept in turn, so a second rollback undoes the first.</summary>
    public async Task<string> RollbackAsync(AgentId? kind, CancellationToken ct)
    {
        var kinds = kind is null ? [.. toolchain.All().Where(e => e.Value.Previous is not null).Select(e => new AgentId(e.Key))] : new List<AgentId> { kind };
        if (kinds.Count == 0) throw new InvalidOperationException("no kind of agent has a previous version kept to roll back to");
        var said = new List<string>();
        foreach (var each in kinds) said.Add(await OneAtATime(each, () => RollbackOneAsync(each, ct), ct));
        return string.Join("\n", said);
    }

    async Task<string> RollbackOneAsync(AgentId each, CancellationToken ct)
    {
        var current = toolchain.Entry(each);
        if (current?.Previous is not { } previous) throw new InvalidOperationException($"{each.Value} has no previous version kept to roll back to");
        Check(previous.Version);
        if (!File.Exists(toolchain.Full(previous.Path)))
            throw new InvalidOperationException($"{each.Value} {previous.Version} is no longer installed, so it cannot be rolled back to");
        var adapter = Adapter(each);
        if (await ShakeHandsAsync(adapter, previous, Path.Combine(toolchain.Folder, each.Value, previous.Version), ct) is { } why)
            throw new InvalidOperationException($"{each.Value} {previous.Version} did not pass the handshake, so the record is unchanged: {why}");
        toolchain.Set(each, previous with { Previous = current with { Previous = null } });
        return $"{each.Value} rolled back from {current.Version} to {previous.Version}";
    }

    static AgentAdapter Adapter(AgentId kind) => Packaged.FirstOrDefault(a => a.Id == kind)
        ?? throw new ArgumentException($"'{kind.Value}' is not an agent that ships as a package; the kinds that do are {Names}");

    async Task<string> UpdateOneAsync(AgentAdapter adapter, string? version, CancellationToken ct)
    {
        var kind = adapter.Id.Value;
        var package = adapter.Package!;
        var began = clock.GetUtcNow();
        // A driver built for one version runs that one alone: another named is refused before anything installs.
        if (adapter.Pin is { } pin && version is not null && version != pin)
            throw new InvalidOperationException($"{kind} runs only {package} {pin}, the version its driver is built for; {version} is not installed");
        try { version ??= adapter.Pin ?? await installer.LatestAsync(package, ct); }
        catch (InvalidOperationException e) { throw new InvalidOperationException($"{kind}: the latest version of {package} could not be found: {e.Message}"); }
        Check(version);
        var current = toolchain.Entry(adapter.Id);
        if (current is { } same && same.Package == package && same.Version == version) return $"{kind} is already at {version}";

        var folder = Inside(kind, version);
        ToolEntry entry;
        var fresh = !(current?.Previous is { } kept && kept.Version == version && kept.Package == package);
        if (!fresh) entry = current!.Previous! with { Previous = null };   // still installed
        else
        {
            if (Directory.Exists(folder)) Delete(kind, folder);   // what an earlier try left
            try
            {
                var program = await installer.InstallAsync(package, version, folder, ct);
                var cli = adapter.FindCli(folder);
                entry = new ToolEntry(package, version, toolchain.Kept(program), cli is null ? null : toolchain.Kept(cli));
            }
            catch (InvalidOperationException e)
            {
                Delete(kind, folder);
                throw new InvalidOperationException($"{kind} {version} was not installed: {e.Message}");
            }
            catch (OperationCanceledException)   // the owner's cancel: what it laid down goes, and no record was made
            {
                Delete(kind, folder);
                throw;
            }
        }

        string? why;
        try { why = await ShakeHandsAsync(adapter, entry, folder, ct); }
        catch (OperationCanceledException)
        {
            if (fresh) Delete(kind, folder);
            throw;
        }
        if (why is not null)
        {
            if (fresh) Delete(kind, folder);
            throw new InvalidOperationException($"{kind} {version} was installed but did not pass the handshake, so the record is unchanged: {why}");
        }

        toolchain.Set(adapter.Id, entry with { Previous = current is null ? null : current with { Previous = null } });
        Prune(kind, [version, current?.Version]);
        return $"{kind} {current?.Version ?? "(none)"} -> {version} (installed and checked in {(clock.GetUtcNow() - began).TotalSeconds:0.#} s)";
    }

    /// <summary>The ACP `initialize` handshake with the candidate program under the launch environment its agent gets, in a home of its own.
    /// Null when the agent answered it; else why not.</summary>
    async Task<string?> ShakeHandsAsync(AgentAdapter adapter, ToolEntry entry, string folder, CancellationToken ct)
    {
        var program = toolchain.Full(entry.Path);
        var cli = entry.Cli is null ? null : toolchain.Full(entry.Cli);
        var home = Path.Combine(toolchain.Folder, ".check", adapter.Id.Value);
        var spec = LaunchEnvironment.Prepare(adapter, new LaunchInput(home, folder, LaunchEnvironment.Own(), cli, program, Scratch: home + "-launch"));   // a launch's own files beside its check home
        IProcess process;
        try { process = held.Start(spec, $"toolchain:{adapter.Id.Value}"); }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException) { return $"it could not be started: {e.Message}"; }
        await using var _ = process;
        var stderr = new Stderr(process);
        var peer = new JsonLinesPeer(process.Lines, process.Input, process.Exited, clock, (_, _) => { });   // the one way JSON-RPC is spoken; what the agent asks of the handshake is not answered
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(bound);
        try
        {
            return await peer.RequestAsync("initialize", AcpTransport.Hello(), limit.Token) is JsonObject result
                && (result["agentCapabilities"] is not null || result["protocolVersion"] is not null) ? null
                : "its answer to initialize named no protocol version or capabilities";
        }
        catch (PeerError e) when (!e.FromExit) { return $"it refused initialize: {e.Message}"; }
        catch (Exception e) when (e is PeerError or IOException)   // its exit, or a pipe it closed before it was written to
        {
            return "it ended before it answered initialize" + Said(await stderr.TailAsync());
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return $"it did not answer initialize within {bound.TotalSeconds:0} s" + Said(await stderr.TailAsync());
        }
    }

    static string Said(string words) => words.Length == 0 ? "" : ": " + words;

    // A version is a folder name and an npm argument: a plain semver, never a path or a range, whether root named it or the registry did.
    static readonly System.Text.RegularExpressions.Regex Semver = new(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static void Check(string version)
    {
        if (!Semver.IsMatch(version)) throw new InvalidOperationException($"'{version}' is not a version: a version is a plain semver such as 1.2.3 (never a path, a range or a tag)");
    }

    // The folder of one version of a kind, which must resolve inside `toolchain/<kind>/` once its path is made absolute.
    string Inside(string kind, string version)
    {
        var root = Path.GetFullPath(Path.Combine(toolchain.Folder, kind)) + Path.DirectorySeparatorChar;
        var folder = Path.GetFullPath(Path.Combine(root, version));
        if (!folder.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) || folder.Length == root.Length)
            throw new InvalidOperationException($"version '{version}' does not lie inside the toolchain folder of {kind}");
        return folder;
    }

    // Everything under the kind that is not the new version, the one it replaces, or one a running agent was started from (the process
    // records name the programs; it goes at the first update after that agent ends).
    void Prune(string kind, IEnumerable<string?> keep)
    {
        var kept = keep.OfType<string>().ToHashSet(StringComparer.Ordinal);
        var kindFolder = Path.Combine(toolchain.Folder, kind);
        var live = held.LivePrograms().Select(p => Path.GetFullPath(p, toolchain.Folder)).ToList();
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var old in Directory.GetDirectories(kindFolder).Where(d => !kept.Contains(Path.GetFileName(d))))
        {
            var prefix = Path.GetFullPath(old) + Path.DirectorySeparatorChar;
            if (live.Any(p => p.StartsWith(prefix, comparison))) continue;
            Delete(kind, old);
        }
    }

    // Every delete of the updater checks first that the folder lies inside `toolchain/<kind>/`, below it.
    void Delete(string kind, string folder)
    {
        var root = Path.GetFullPath(Path.Combine(toolchain.Folder, kind)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(folder);
        if (!full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) || full.Length == root.Length)
            throw new InvalidOperationException($"'{folder}' is not inside the toolchain folder of {kind}, so nothing was deleted");
        try { Directory.Delete(full, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a file still in use is left; the next update removes it */ }
    }
}
