namespace Daoris.Map;

/// <summary>Reads what the projects of one workspace provide and use. Give it what was kept from the last time, and it reads only what changed since. It keeps
/// locations and what the readers found, never a file's text.</summary>
public sealed class ProjectAnalysis(Readers readers, TimeProvider clock)
{
    public ProjectAnalysis() : this(new(Readers.Starters), TimeProvider.System) { }

    /// <summary>What was read anew. A project <paramref name="asked"/> does not name is opened only where the kinds it was read under are no longer the
    /// workspace's. One that cannot be read keeps what is known of it, with the reason in its coverage.</summary>
    /// <param name="workspace">The files of every project of the workspace, by its name.</param>
    /// <param name="kept">What is known of them, by the same names.</param>
    /// <param name="asked">The projects to look at, or all.</param>
    /// <param name="ct">Ends the reading.</param>
    public Task<IReadOnlyList<ProjectRead>> ReadAsync(IReadOnlyDictionary<string, IProjectFiles> workspace, IReadOnlyDictionary<string, ProjectRead>? kept = null,
        IReadOnlySet<string>? asked = null, CancellationToken ct = default) =>
        new Reading(readers, clock, workspace, kept ?? new Dictionary<string, ProjectRead>(), ct).ReadAsync(asked);

    sealed class Reading(Readers readers, TimeProvider clock, IReadOnlyDictionary<string, IProjectFiles> workspace, IReadOnlyDictionary<string, ProjectRead> kept, CancellationToken ct)
    {
        sealed record Opened(string Version, IReadOnlyDictionary<string, string>? Files, MapDeclaration Declaration, string? Text, string? Failure);
        readonly Dictionary<string, Opened> opened = [];
        readonly Dictionary<string, ProjectRead> results = [];

        public async Task<IReadOnlyList<ProjectRead>> ReadAsync(IReadOnlySet<string>? asked)
        {
            foreach (var name in workspace.Keys.Where(name => asked?.Contains(name) != false)) await OpenAsync(name);
            if (opened.Count + results.Count == 0) return [];
            string[] Kinds() => MapDeclaration.KindsOf(workspace.Keys.Select(name => opened.GetValueOrDefault(name)?.Declaration
                ?? kept.GetValueOrDefault(name)?.Declaration ?? MapDeclaration.Empty));
            var kinds = Kinds();
            // One that could never be read has nothing to interpret again. Whoever asks for it tries it.
            bool Behind(string name) => !opened.ContainsKey(name) && !results.ContainsKey(name) &&
                (!kept.TryGetValue(name, out var peer) || peer.Coverage.Analysed && !kinds.SequenceEqual(peer.Kinds));
            // A peer's declaration can have moved and bring a kind of its own, so ask again until none is behind.
            while (workspace.Keys.Where(Behind).ToArray() is { Length: > 0 } peers)
            {
                foreach (var name in peers) await OpenAsync(name);
                kinds = Kinds();
            }
            foreach (var (name, project) in opened) results[name] = await InterpretAsync(name, project, kinds);
            return [.. results.Values];
        }

        // Whoever ends the reading hears of it. Anything else that fails is said of the project or the file.
        bool Told(Exception e) => e is not OperationCanceledException || !ct.IsCancellationRequested;

        static string Why(Exception e) => e is Unreadable or IOException or InvalidDataException or ArgumentException ? e.Message : $"Could not be read ({e.GetType().Name}).";

        async Task TextsAsync(string name, IEnumerable<string> ids, Action<string, string?, string?> each)
        {
            var left = ids.ToHashSet();
            if (left.Count == 0) return;
            var why = "It was listed and is not there.";
            try
            {
                await workspace[name].ReadAsync([.. left], (id, text, reason) =>
                {
                    ct.ThrowIfCancellationRequested();
                    if (left.Remove(id)) each(id, text, reason);
                }, ct);
            }
            catch (Exception e) when (Told(e)) { why = Why(e); }
            foreach (var id in left) each(id, null, why);
        }

        async Task OpenAsync(string name)
        {
            var prior = kept.GetValueOrDefault(name);
            try
            {
                var version = await workspace[name].VersionAsync(ct);
                if (prior?.Coverage.Commit == version && prior.Coverage.Failure is null && prior.Coverage.Readers.Keys.SequenceEqual(readers.Names) &&
                    prior.Files.All(f => Reusable(f, f.Path, f.Blob)))
                {
                    opened[name] = new(version, null, prior.Declaration, null, null);
                    return;
                }
                var files = await workspace[name].FilesAsync(version, ct);
                var declaration = MapDeclaration.Empty;
                string? text = null, failure = null;
                if (files.TryGetValue(MapDeclaration.File, out var id))
                {
                    if (Reusable(prior?.Files.FirstOrDefault(f => f.Path == MapDeclaration.File), MapDeclaration.File, id)) declaration = prior!.Declaration;
                    else
                    {
                        await TextsAsync(name, [id], (_, came, why) => (text, failure) = (came, why));
                        if (text is not null) declaration = MapDeclaration.Parse(text);
                    }
                }
                opened[name] = new(version, files, declaration, text, failure);
            }
            catch (Exception e) when (Told(e))
            {
                var old = prior ?? ProjectRead.None(name);
                results[name] = old with { Coverage = old.Coverage with { Failure = Why(e) } };
            }
        }

        bool Reusable(FileRead? last, string path, string id) => last is { Failure: null } && last.Blob == id && readers.Claim(path) == (last.Reader, last.Version);

        async Task<ProjectRead> InterpretAsync(string name, Opened project, string[] kinds)
        {
            var prior = kept.GetValueOrDefault(name);
            var sameKinds = prior?.Kinds.SequenceEqual(kinds) == true;
            if (project.Files is null && sameKinds)
                return prior! with { Coverage = prior!.Coverage with { At = clock.GetUtcNow() } };
            var previous = prior?.Files.ToDictionary(f => f.Path);
            var unread = project.Files is null ? new Dictionary<string, int>(prior!.Coverage.Unread) : [];
            var excluded = project.Files is null ? prior!.Coverage.Excluded : 0;
            var (claimed, read) = (new List<(string Path, string Id, string Reader, int Version)>(), new Dictionary<string, FileRead>());
            foreach (var (path, id) in project.Files ?? prior!.Files.ToDictionary(f => f.Path, f => f.Blob))
            {
                if (project.Declaration.Excludes(path)) { excluded++; continue; }
                if (readers.Claim(path) is not var (reader, version))
                {
                    var type = Path.GetExtension(path);
                    unread[type] = unread.GetValueOrDefault(type) + 1;
                    continue;
                }
                claimed.Add((path, id, reader, version));
                // Only declarations interpret a workspace kind. Rebind all reused evidence to this version.
                if (previous?.GetValueOrDefault(path) is { } last && Reusable(last, path, id) && (path != MapDeclaration.File || sameKinds)) read.Add(path, last);
            }
            void Interpret((string Path, string Id, string Reader, int Version) file, string? text, string? why)
            {
                var said = new FileRead(file.Path, file.Id, file.Reader, file.Version, [], why, []);
                if (text is not null)
                    try
                    {
                        var (halves, notes) = readers.Read(file.Path, text, kinds)!;
                        said = said with { Found = halves, Notes = notes };
                    }
                    catch (Exception e) { said = said with { Failure = Why(e) }; }
                read[file.Path] = said;
            }
            // The declaration was read before the rest, for what it excludes.
            if ((project.Text ?? project.Failure) is not null)
                foreach (var file in claimed.Where(f => f.Path == MapDeclaration.File)) Interpret(file, project.Text, project.Failure);
            // Two files can be one content.
            var wanted = claimed.Where(f => !read.ContainsKey(f.Path)).ToLookup(f => f.Id);
            await TextsAsync(name, wanted.Select(files => files.Key), (id, text, why) =>
            {
                foreach (var file in wanted[id]) Interpret(file, text, why);
            });
            FileRead[] files = [.. claimed.Select(f => read[f.Path])];
            var coverage = new Covered(name, project.Version, clock.GetUtcNow(),
                readers.Names.ToDictionary(r => r, r => files.Count(f => f.Reader == r && f.Failure is null)),
                [.. files.Where(f => f.Failure is not null).Select(f => new FileIssue(f.Path, f.Failure!))], unread, excluded,
                [.. files.SelectMany(f => f.Notes.Select(n => new FileIssue(f.Path, n)))], null);
            return new(coverage, project.Declaration, kinds, files);
        }
    }
}
