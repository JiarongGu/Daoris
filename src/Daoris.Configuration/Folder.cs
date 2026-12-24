using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>Configuration's settings folder at `path`, read through its lease (note 39): every settings file in it and in each folder in it, a file named
/// as no scope's left out. Check wider scopes first so a repository conflict stays with that repository.
/// Refuse conflicts and keep the last good settings where they still fit. With no good snapshot a failed extension blocks
/// that scope. Publish the whole read together and compare it with what was last told.</summary>
sealed class Folder(Handle handle, string path, ILease lease, Services services, RecordWrites writes, IAccountCatalog? accounts, StringComparer folders,
    StringComparer variables, Func<string, string> portable)
{
    readonly HalClient hal = new(handle);
    public Services Services { get; } = services;
    public StringComparer Variables { get; } = variables;
    SortedDictionary<string, (SettingsFile File, string Hash, string Text)> inForce = new(StringComparer.Ordinal);
    Dictionary<string, string> problems = [];
    public string? ReadFailure { get; set; }
    bool recovered;

    public string ActiveHash(string name) => inForce.TryGetValue(name, out var file) && file.File.Refusal is null ? file.Hash : "";

    public async Task<ScopeReading> InspectAsync(string name, string? workspace, string? permissionRole, string? request)
    {
        var bytes = await OnDiskAsync(name).ConfigureAwait(false);
        var scope = Scope.Of(name)!.Value.Scope;
        var place = scope.At(Files, workspace);
        var chain = place.Chain(Files);
        var sources = chain.Where(f => f.Refusal is null).ToDictionary(f => f.Name,
            f => JsonElement.Parse(inForce[f.Name].Text.TrimStart('\uFEFF')));
        var issues = new Dictionary<string, string>(problems);
        if (ReadFailure is not null) issues[Scope.Folder] = ReadFailure;
        var choices = inForce.Keys.Concat(problems.Keys).Append(name).Append(Scope.Machine.File(false))
            .Distinct().Select(Scope.Choice).OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        var groups = Enum.GetValues<ScopeKind>().Where(kind => kind != ScopeKind.Plugin).Select(kind => new ScopeGroup(kind, kind != ScopeKind.Person,
            [.. choices.Where(c => c.Kind == kind)])).ToArray();
        var workspaces = scope.Depth == 2 ? choices.Where(c => c.Kind == ScopeKind.Workspace).Select(c => c.Name)
            .Concat(choices.Select(c => c.Workspace)).Append(place.Workspace).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray() : [];
        var selected = Scope.Choice(name);
        var casts = new List<RoleCast>();
        RolePermissions? permissions = null;
        var rows = SettingHistory.Read(selected, sources, chain, Files.Select(f => f.Plugin).OfType<Plugin>(), place, permissionRole, (role, profile) =>
        {
            casts.Add(new(role, profile.Pinned ? profile.Cast : profile.Cast with { Account = null }, profile.Next));
            if ((role ?? "") == permissionRole)
                permissions = RolePermissions.Inspect(Services, profile, place, permissionRole, Revision,
                    Scope.Stem(scope.File(!selected.Grants)), chain, request);
        }, Variables);
        var machine = inForce.GetValueOrDefault(Scope.Machine.File(false)).File;
        return new(selected, scope.Owner ?? workspace, groups, workspaces,
            bytes is null ? "" : Encoding.UTF8.GetString(SettingsFile.Content(bytes)),
            bytes is null ? "" : Hashes.Of(bytes), ActiveHash(name), issues,
            machine?.General ?? new(), rows, casts, Revision, permissions)
            { Companions = [.. machine?.Companions.Values ?? []], Regulars = RegularPlace.All(Files) };
    }

    /// <summary>Each file as last told, by the SHA-256 of its bytes.</summary>
    IReadOnlyDictionary<string, string> told = ImmutableSortedDictionary<string, string>.Empty;
    SwitchFailure[] failures = [];
    public bool HasFailedSwitches => failures.Length > 0;

    /// <summary>The files in force as told: each by its name and the SHA-256 of its bytes.</summary>
    string listing = "{}";

    public IReadOnlyList<SettingsFile> Files { get; private set; } = [];

    /// <summary>The files in force, each by its name with the SHA-256 of its bytes.</summary>
    public ImmutableSortedDictionary<string, string> Hashed { get; private set; } = ImmutableSortedDictionary<string, string>.Empty;

    /// <summary>The SHA-256 of the files in force as told.</summary>
    public string Revision => Hashes.Of(Encoding.UTF8.GetBytes(listing));

    public async Task<Action> ReadAsync(CancellationToken until)
    {
        var rejected = new Dictionary<string, string>();
        var read = new List<(string Name, Scope Scope, bool Grants, byte[] Bytes, string Hash, bool Unchanged)>();
        foreach (var path in await Listed().ConfigureAwait(false))
        {
            var name = $"{Scope.Folder}/{path}";
            if (Scope.Of(name) is not ({ } scope, var grants) || await lease.ReadAsync(path, until).ConfigureAwait(false) is not { } bytes) continue;
            var hash = Hashes.Of(bytes);
            var unchanged = inForce.TryGetValue(name, out var was) && was.File.Refusal is null && was.Hash == hash;
            read.Add((name, scope, grants, bytes, hash, unchanged));
        }
        var next = new SortedDictionary<string, (SettingsFile File, string Hash, string Text)>(StringComparer.Ordinal);
        // A new or edited scope cannot take an unchanged peer's queue by sorting ahead of it.
        foreach (var (name, scope, grants, bytes, hash, unchanged) in read.OrderBy(f => f.Scope.Depth)
            .ThenByDescending(f => f.Unchanged).ThenBy(f => f.Name, StringComparer.Ordinal))
        {
            var was = inForce.GetValueOrDefault(name);
            var others = next.Values.Select(f => f.File).ToList();
            var (file, why) = ((SettingsFile?)null, (string?)null);
            var extensionFailure = false;
            var taken = false;
            try
            {
                file = unchanged && !was.File.Extended ? was.File : Spelled(SettingsFile.Read(Services, bytes, scope, grants));
                extensionFailure = file.Extended;
                file = await ExtendAsync(file, others, until).ConfigureAwait(false);
                why = file.Clash(others);
            }
            catch (FormatException e)
            {
                why = e.Message;
                taken = e is TakenFolderException;
                // The conflict may come from another file's extension and this file's ordinary cells.
                extensionFailure = file is not null || DeclaresExtensions(bytes);
            }
            if (why is null) next[name] = (file!, hash, Encoding.UTF8.GetString(bytes));
            else
            {
                // A taken folder keeps no last good reading: it would stand beside the name that took the folder.
                if (!taken && was.File is { Refusal: null } good && good.Clash(others) is null)
                {
                    try { good.CheckExtensions(others); next[name] = was; }
                    catch (FormatException conflict) { why = conflict.Message; }
                }
                if (!next.ContainsKey(name) && !grants && (extensionFailure || was.File is { Extended: true } or { Refusal: not null }))
                {
                    // No good snapshot exists. Losing a declared restriction must
                    // not silently make full-harness sessions possible here.
                    // The registration survives a missing checkout. Map must be able to report that failure.
                    var blocked = SettingsFile.Read(Services, """{"version":1}""", scope) with { Refusal = why, Registration = taken ? null : file?.Registration };
                    next[name] = (blocked, hash, Encoding.UTF8.GetString(bytes));
                }
                rejected[name] = why;
                await handle.SendAdmittedAsync(new Message(ConfigurationService.Rejected, name) { Text = why }).ConfigureAwait(false);
            }
        }
        return () =>
        {
            recovered = ReadFailure is not null || problems.Keys.Except(rejected.Keys).Any();
            ReadFailure = null;
            problems = rejected;
            inForce = next;
            var path = Scope.Machine.File(false);
            if (accounts is not null && next.TryGetValue(path, out var item))
                next[path] = (item.File with { Catalog = accounts }, item.Hash, item.Text);
            Files = [.. next.Values.Select(f => f.File)];
            Hashed = next.ToImmutableSortedDictionary(f => f.Key, f => f.Value.Hash, StringComparer.Ordinal)
                .SetItems(Files.SelectMany(f => f.Sources));
            accounts?.Configure(new(Files, Variables));
            listing = JsonSerializer.Serialize(Hashed);
        };
    }

    static bool DeclaresExtensions(byte[] bytes)
    {
        try
        {
            var root = JsonElement.Parse(SettingsFile.Content(bytes));
            return root.ValueKind == JsonValueKind.Object &&
                root.EnumerateObject().Any(p => p.Name is "outsideRules" or "repositoryFolder");
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Write the file whole and return its text. No text removes a plugin's registration: a scope's file is never removed.</summary>
    public async Task<string> ReplaceAsync(string name, string text, string replaces, byte[]? disk, CancellationToken until,
        bool editor = false, bool checkCancellation = false)
    {
        if (text.Length == 0 && Scope.Of(name)!.Value.Scope.Kind == ScopeKind.Plugin)
        {
            SettingsFile.CheckReplaced(name, replaces, disk);
            if (disk is null) return text;
            var gone = await hal.DeleteAsync($"{path}/{Path(name)}", writes.Deadline, cancel: until).ConfigureAwait(false);
            return gone.Fault is { } fault ? throw new HalFault(fault, gone.Reason) : text;
        }
        var (file, replacement) = SettingsFile.Replacing(Services, text, name, replaces, disk, editor);
        var peers = Files.Where(f => f.Name != name && f.Scope.Depth <= file.Scope.Depth);
        await ExtendAsync(Spelled(file), peers, until).ConfigureAwait(false);
        if (checkCancellation) until.ThrowIfCancellationRequested();
        await WriteAsync(name, replacement).ConfigureAwait(false);
        return replacement;
    }

    // A person names a folder as their system does, in the file or in the window. The file keeps their spelling; the registration told to others does not.
    SettingsFile Spelled(SettingsFile file) => file.Registration is { } given
        ? file with { Registration = given with { Folder = portable(given.Folder) } } : file;

    async Task<SettingsFile> ExtendAsync(SettingsFile file, IEnumerable<SettingsFile> others, CancellationToken until)
    {
        var root = file.RepositoryFolder?.TrimEnd('/');
        // One folder is one repository: two names for it would give a task two destinations and the map two repositories.
        var peers = file.Registration is { } mine ? others.Where(o => o.Registration is { } other && other.Name != mine.Name).ToArray() : [];
        void Refuse(Repository taken, string at = "") =>
            throw new TakenFolderException($"{file.Name} is refused: {file.RepositoryFolder} is already registered as {taken.Name}{at}");
        if (peers.FirstOrDefault(o => o.Registration!.At(file.RepositoryFolder!, folders))?.Registration is { } same) Refuse(same);
        // The peer's identity is from when it was read. Its letter can stand for another share since, or its folder be moved.
        async Task IdentifyAsync(ILease source)
        {
            if ((await source.StatAsync("").ConfigureAwait(false))?.Identity is not { } identity) return;
            foreach (var peer in peers.Where(o => o.FolderIdentity == identity))
                if ((await hal.StatAsync(peer.RepositoryFolder!, writes.Deadline, until).ConfigureAwait(false)).Value?.Identity == identity)
                    Refuse(peer.Registration!, $" at {peer.RepositoryFolder}");
            file = file with { FolderIdentity = identity };
        }
        async Task Include(string path, bool repository)
        {
            var split = path.LastIndexOf('/');
            if (split < 0 || split == path.Length - 1) throw new FormatException($"{path} needs a folder and file name");
            var folder = path[..(split + 1)];
            try
            {
                var opened = await writes.RetryAsync(() => hal.OpenLeaseAsync(folder, writes.Deadline, cancel: until), until,
                    repeat: result => result.Fault is Fault.Busy or Fault.Interrupted or Fault.TimedOut).ConfigureAwait(false);
                using var source = opened.Value ?? throw new FormatException($"{path} cannot be read: {opened.Reason}");
                if (repository) await IdentifyAsync(source).ConfigureAwait(false);
                var bytes = await source.ReadAsync(path[(split + 1)..], until).ConfigureAwait(false);
                if (bytes is null) throw new FormatException($"{path} is missing");
                file = file.Include(Services, path, bytes, repository);
            }
            catch (Exception e) when (e is HalFault or IOException or TimeoutException)
            {
                throw new FormatException($"{path} cannot be read: {e.Message}", e);
            }
        }
        if (root is not null) await Include($"{root}/daoris.json", true).ConfigureAwait(false);
        foreach (var name in file.Outside.SelectMany(list => list.Paths).Select(portable))
        {
            var path = name.StartsWith('/') || name is [_, ':', '/', ..] ? name :
                root is not null ? $"{root}/{name}" : throw new FormatException($"{name} needs an absolute path");
            await Include(path, false).ConfigureAwait(false);
        }
        file.CheckExtensions(others);
        return file;
    }

    /// <summary>A file's bytes now, by its name under Daoris's home, read through the lease; none where there is no file.</summary>
    public async Task<byte[]?> OnDiskAsync(string name) => await lease.ReadAsync(Path(name)).ConfigureAwait(false);

    /// <summary>Merge into the file on disk under the lease, including approvals the last reload could not read.</summary>
    public async Task GrantAsync(Scope scope, string role, IReadOnlyDictionary<string, Declaration> approved)
    {
        var name = scope.File(grants: true);
        var current = await OnDiskAsync(name).ConfigureAwait(false) is { } bytes ? SettingsFile.Read(Services, bytes, scope, grants: true) : null;
        await WriteAsync(name, SettingsFile.Granted(current, role, approved)).ConfigureAwait(false);
    }

    /// <summary>A file, by its name under Daoris's home, written whole through the lease, its folder made first where there is none.</summary>
    async Task WriteAsync(string name, string text)
    {
        var path = Path(name);
        await lease.CreateFolderAsync(path[..Math.Max(path.LastIndexOf('/'), 0)]).ConfigureAwait(false);
        await lease.WriteWholeAsync(path, Encoding.UTF8.GetBytes(text)).ConfigureAwait(false);
    }

    static string Path(string name) => name[(Scope.Folder.Length + 1)..];

    /// <summary>`config.loaded@1`, at a start: the files in force by their hashes and the revision over them.</summary>
    public Task TellLoadedAsync() => TellAsync(ConfigurationService.Loaded, "");

    /// <summary>Report changed files and cleared refusals. Return whether files actually changed,
    /// so a recovery alone cannot spend a pending write's cause.</summary>
    public async Task<bool> TellChangedAsync(string cause, SwitchFailure[] currentFailures)
    {
        var changed = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var now = Hashed;
        foreach (var name in now.Keys.Union(told.Keys))
            if (now.GetValueOrDefault(name) != told.GetValueOrDefault(name)) changed[name] = inForce.GetValueOrDefault(name).Text ?? now.GetValueOrDefault(name);
        // A successful retry or release can end the last live grant without changing a file.
        var switched = !failures.SequenceEqual(currentFailures);
        if (changed.Count > 0 || recovered || switched)
        {
            await TellAsync(ConfigurationService.Changed,
                $$""","cause":{{cause}},"changed":{{JsonSerializer.Serialize(changed)}},"switchFailures":{{JsonSerializer.Serialize(currentFailures, Given.Wire)}}""",
                switched || changed.Keys.Any(key => Scope.Of(key)?.Grants == true)).ConfigureAwait(false);
            failures = currentFailures;
            recovered = false;
        }
        return changed.Count > 0;
    }

    /// <summary>`config.changed@1` told with the starter cause alone, no file in force changed by it: the copy of the templates a reload's cause may not carry,
    /// or the templates a want of a ready account left out.</summary>
    // Telling marks what is in force as told, which is true here: a reload tells its own changes before the copy is told.
    public Task TellStarterAsync(string cause) =>
        TellAsync(ConfigurationService.Changed, $$""","cause":{{cause}},"changed":{},"switchFailures":{{JsonSerializer.Serialize(failures, Given.Wire)}}""", false);

    async Task TellAsync(string kind, string more, bool includeGrants = true)
    {
        var telling = Hashed;
        var repositories = JsonSerializer.Serialize(Files.Select(f => f.Registration).OfType<Repository>(), JsonSerializerOptions.Web);
        var plugins = JsonSerializer.Serialize(Files.Select(f => f.Plugin).OfType<Plugin>(), JsonSerializerOptions.Web);
        // A load also catches removals made between runs. Report the approvals themselves,
        // including ones currently shadowed by another scope or a different declaration.
        if (includeGrants)
        {
            var grants = from file in Files where file.Grants
                         from role in file.Roles from door in role.Value.Doors
                         select new StandingGrant(file.Scope.Name, role.Key, door.Key, door.Value.Approved!);
            more += $$""","grants":{{JsonSerializer.Serialize(grants, Given.Wire)}}""";
        }
        await handle.SendAdmittedAsync(new Message(kind, Scope.Folder) { Body = $$"""{"revision":"{{Revision}}","files":{{listing}},"repositories":{{repositories}},"plugins":{{plugins}}{{more}}}""" })
            .ConfigureAwait(false);
        told = telling;
    }

    /// <summary>The files in the lease's folder and in each folder there that scopes' files are kept in, each path under it.</summary>
    async Task<List<string>> Listed()
    {
        var paths = new List<string>();
        var folders = new Queue<string>([""]);
        while (folders.TryDequeue(out var folder))
            foreach (var (path, entry) in await lease.ListAsync(folder).ConfigureAwait(false))
                if (!entry.Folder) paths.Add(path);
                else if (Scope.Holds(path)) folders.Enqueue(path);
        return paths;
    }
}

sealed class TakenFolderException(string message) : FormatException(message);
