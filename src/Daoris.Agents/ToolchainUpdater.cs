using System.ComponentModel;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using static Daoris.Agents.Json;

namespace Daoris.Agents;

/// <summary>Updates the agents' programs: installs a version into `toolchain/<kind>/<version>/`, starts it for an ACP `initialize` handshake
/// and nothing more (no session, no model turn), and only when the handshake passes switches the record, keeping the version it replaces
/// for a rollback and removing every older one. A failure of the install or the handshake leaves the record as it was and says why.</summary>
public sealed class ToolchainUpdater(Toolchain toolchain, IToolInstaller installer, HeldProcesses held, IClock clock, TimeSpan? handshakeBound = null)
{
    readonly TimeSpan bound = handshakeBound ?? TimeSpan.FromSeconds(30);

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
            try { said.Add(await UpdateOneAsync(adapter, version, ct)); }
            catch (InvalidOperationException e) { failed.Add(e.Message); }
        }
        if (failed.Count > 0) throw new InvalidOperationException(string.Join("\n", failed.Concat(said.Select(s => "(" + s + ")"))));
        return string.Join("\n", said);
    }

    /// <summary>Puts a kind back on the version it kept (every kind that has one when none is named). The version it leaves is kept in turn,
    /// so a second rollback undoes the first.</summary>
    public string Rollback(AgentId? kind)
    {
        var kinds = kind is null ? [.. toolchain.All().Where(e => e.Value.Previous is not null).Select(e => new AgentId(e.Key))] : new List<AgentId> { kind };
        if (kinds.Count == 0) throw new InvalidOperationException("no kind of agent has a previous version kept to roll back to");
        var said = new List<string>();
        foreach (var each in kinds)
        {
            var current = toolchain.Entry(each);
            if (current?.Previous is not { } previous) throw new InvalidOperationException($"{each.Value} has no previous version kept to roll back to");
            if (!File.Exists(toolchain.Full(previous.Path)))
                throw new InvalidOperationException($"{each.Value} {previous.Version} is no longer installed, so it cannot be rolled back to");
            toolchain.Set(each, previous with { Previous = current with { Previous = null } });
            said.Add($"{each.Value} rolled back from {current.Version} to {previous.Version}");
        }
        return string.Join("\n", said);
    }

    static AgentAdapter Adapter(AgentId kind) => Packaged.FirstOrDefault(a => a.Id == kind)
        ?? throw new ArgumentException($"'{kind.Value}' is not an agent that ships as a package; the kinds that do are {Names}");

    async Task<string> UpdateOneAsync(AgentAdapter adapter, string? version, CancellationToken ct)
    {
        var kind = adapter.Id.Value;
        var package = adapter.Package!;
        var began = clock.Now;
        try { version ??= await installer.LatestAsync(package, ct); }
        catch (InvalidOperationException e) { throw new InvalidOperationException($"{kind}: the latest version of {package} could not be found: {e.Message}"); }
        var current = toolchain.Entry(adapter.Id);
        if (current is { } same && same.Package == package && same.Version == version) return $"{kind} is already at {version}";

        var folder = Path.Combine(toolchain.Folder, kind, version);
        ToolEntry entry;
        var fresh = !(current?.Previous is { } kept && kept.Version == version && kept.Package == package);
        if (!fresh) entry = current!.Previous! with { Previous = null };   // still installed
        else
        {
            if (Directory.Exists(folder)) Delete(folder);   // what an earlier try left
            try
            {
                var program = await installer.InstallAsync(package, version, folder, ct);
                var cli = adapter.FindCli(folder);
                entry = new ToolEntry(package, version, toolchain.Kept(program), cli is null ? null : toolchain.Kept(cli));
            }
            catch (InvalidOperationException e)
            {
                Delete(folder);
                throw new InvalidOperationException($"{kind} {version} was not installed: {e.Message}");
            }
        }

        if (await ShakeHandsAsync(adapter, entry, folder, ct) is { } why)
        {
            if (fresh) Delete(folder);
            throw new InvalidOperationException($"{kind} {version} was installed but did not pass the handshake, so the record is unchanged: {why}");
        }

        toolchain.Set(adapter.Id, entry with { Previous = current is null ? null : current with { Previous = null } });
        Prune(kind, [version, current?.Version]);
        return $"{kind} {current?.Version ?? "(none)"} -> {version} (installed and checked in {(clock.Now - began).TotalSeconds:0.#} s)";
    }

    /// <summary>The ACP `initialize` handshake with the candidate program under the launch environment its agent gets, in a home of its own.
    /// Null when the agent answered it; else why not.</summary>
    async Task<string?> ShakeHandsAsync(AgentAdapter adapter, ToolEntry entry, string folder, CancellationToken ct)
    {
        var program = toolchain.Full(entry.Path);
        var cli = entry.Cli is null ? null : toolchain.Full(entry.Cli);
        var home = Path.Combine(toolchain.Folder, ".check", adapter.Id.Value);
        var spec = LaunchEnvironment.Prepare(adapter, new LaunchInput(home, folder, LaunchEnvironment.Own(), cli, null, program));
        HeldProcess process;
        try { process = held.Start(spec, $"toolchain:{adapter.Id.Value}"); }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException) { return $"it could not be started: {e.Message}"; }
        await using var _ = process;
        var stderr = new Stderr(process);
        process.Input.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":1,\"clientCapabilities\":{\"sessionFailure\":true}}}");
        process.Input.Flush();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(bound);
        try
        {
            await foreach (var line in process.Lines.WithCancellation(limit.Token))
            {
                if (Parse(line) is not { } message || Number(message["id"]) != 1) continue;
                if (message["error"] is { } error) return $"it refused initialize: {Str(error["message"]) ?? error.ToJsonString()}";
                return message["result"] is JsonObject result && (result["agentCapabilities"] is not null || result["protocolVersion"] is not null) ? null
                    : "its answer to initialize named no protocol version or capabilities";
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return $"it did not answer initialize within {bound.TotalSeconds:0} s" + Said(await stderr.TailAsync());
        }
        return "it ended before it answered initialize" + Said(await stderr.TailAsync());
    }

    static string Said(string words) => words.Length == 0 ? "" : ": " + words;

    // Everything under the kind that is not the new version or the one it replaces.
    void Prune(string kind, IEnumerable<string?> keep)
    {
        var kept = keep.OfType<string>().ToHashSet(StringComparer.Ordinal);
        var kindFolder = Path.Combine(toolchain.Folder, kind);
        foreach (var old in Directory.GetDirectories(kindFolder).Where(d => !kept.Contains(Path.GetFileName(d)))) Delete(old);
    }

    static void Delete(string folder)
    {
        try { Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a file still in use is left; the next update removes it */ }
    }
}
