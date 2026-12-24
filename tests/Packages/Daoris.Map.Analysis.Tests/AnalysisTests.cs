namespace Daoris.Map.Tests;

/// <summary>A book, the pictures it shows and the site that sells it. Only the site has code, and none is a repository.</summary>
public class AnalysisTests
{
    /// <summary>A chapter uses each picture it shows: `![The harbour](art:harbour)`.</summary>
    sealed class ChapterReader : IFileReader
    {
        public string Name => "chapter";
        public int Version => 1;
        public bool Claims(string path) => path.EndsWith(".md");
        public Findings Read(string path, string text) =>
            new([.. text.Split('\n').SelectMany((line, at) => line.Split("](art:").Skip(1).Select(rest => new Found(Side.Consumes, new("picture", rest[..rest.IndexOf(')')]), at + 1)))], []);
    }

    /// <summary>A project's folder as a host may keep it, with what was asked of it.</summary>
    sealed class Shelf(params (string Path, string Text)[] files) : IProjectFiles
    {
        TextFiles Now => new(Files);
        public Dictionary<string, string> Files { get; } = files.ToDictionary(f => f.Path, f => f.Text);
        public bool Away { get; set; }
        public List<string> Asked { get; } = [];

        public Task<string> VersionAsync(CancellationToken ct)
        {
            Asked.Add("version");
            return Away ? throw new IOException("The drive is not connected.") : Now.VersionAsync(ct);
        }
        public Task<IReadOnlyDictionary<string, string>> FilesAsync(string version, CancellationToken ct)
        {
            Asked.Add("files");
            return Now.FilesAsync(version, ct);
        }
        public Task ReadAsync(IReadOnlyCollection<string> ids, Action<string, string?, string?> each, CancellationToken ct) =>
            Now.ReadAsync(ids, (id, text, why) =>
            {
                Asked.Add(text!);
                each(id, text, why);
            }, ct);
        public string[] Told()
        {
            string[] told = [.. Asked];
            Asked.Clear();
            return told;
        }
    }

    [Fact]
    public async Task A_book_its_pictures_and_its_site_are_joined_without_a_repository_and_read_again_only_where_they_changed()
    {
        const string First = "# One\n\n![The harbour](art:harbour) and ![the light](art:lighthouse)", Second = "# Two\n\n![A map](art:island)";
        const string Pictures = """
            {
              "map": { "kinds": ["picture"], "exclude": ["drafts"] },
              "provides": [
                { "kind": "picture", "key": "harbour" },
                { "kind": "picture", "key": "lighthouse" }
              ]
            }
            """;
        var book = new Shelf(("chapters/one.md", First), ("chapters/two.md", Second), ("cover.psd", "8BPS"));
        var art = new Shelf(("daoris.json", Pictures), ("drafts/notes.md", "![Old](art:harbour)"));
        var site = new Shelf(("daoris.json", """{ "consumes": [{ "kind": "api", "key": "Orders" }] }"""));
        var workspace = new Dictionary<string, IProjectFiles> { ["book"] = book, ["art"] = art, ["site"] = site };
        var analysis = new ProjectAnalysis(new([.. Readers.Starters, new ChapterReader()]), TimeProvider.System);
        var kept = new Dictionary<string, ProjectRead>();
        async Task<string[]> Read(params string[] asked)
        {
            var read = await analysis.ReadAsync(workspace, kept, asked.ToHashSet());
            foreach (var project in read) kept[project.Coverage.Repo] = project;
            return [.. read.Select(project => project.Coverage.Repo).Order()];
        }

        Assert.Equal(["art", "book", "site"], await Read("book", "art", "site"));
        var map = new ProjectMap(kept.Values);
        var reached = map.Report("art", "Redraw the lighthouse at dusk.")!;
        Assert.Equal(["art", "book"], reached.Affected);
        Assert.Equal("lighthouse", Assert.Single(reached.Surfaces).Key);
        var uses = map.Report("book")!;
        Assert.Equal([("harbour", "chapters/one.md", 3), ("lighthouse", "chapters/one.md", 3)],
            uses.Uses.Select(edge => (edge.Key.Surface.Key, Assert.Single(edge.Consumed).Path, edge.Consumed[0].Line)));
        Assert.Equal("island", Assert.Single(uses.Unmatched).Surface.Key);
        Assert.Equal(1, uses.Coverage.Unread[".psd"]);
        Assert.Equal(1, map.Report("art")!.Coverage.Excluded);

        // One chapter changes. Nobody opens the others, and the chapter that is the same is not read.
        foreach (var shelf in new[] { book, art, site }) shelf.Told();
        book.Files["chapters/two.md"] = Second.Replace("island", "harbour");
        Assert.Equal(["book"], await Read("book"));
        Assert.Equal(["version", "files", book.Files["chapters/two.md"]], book.Told());
        Assert.Empty(art.Told().Concat(site.Told()));
        Assert.Empty(new ProjectMap(kept.Values).Report("book")!.Unmatched);

        // Another kind in one declaration interprets the other declarations again, and no chapter.
        art.Files["daoris.json"] = Pictures.Replace("\"picture\"]", "\"picture\", \"sound\"]");
        Assert.Equal(["art", "book", "site"], await Read("art"));
        Assert.Equal(["version"], book.Told());
        Assert.Equal(["version", site.Files["daoris.json"]], site.Told());

        // What is known of a project that cannot be reached stays, and says so.
        art.Away = true;
        await Read("art");
        var stale = new ProjectMap(kept.Values).Report("art")!;
        Assert.Equal("The drive is not connected.", stale.Coverage.Failure);
        Assert.All(stale.UsedBy, edge => Assert.True(edge.Stale));
        Assert.Equal(["art", "book"], stale.Affected);
    }

    [Fact]
    public async Task A_person_adds_what_no_file_says_and_a_correction_that_makes_no_sense_here_is_refused_with_the_reason()
    {
        IProjectFiles Files(string text) => new TextFiles([new("package.json", text)]);
        var read = await new ProjectAnalysis().ReadAsync(new Dictionary<string, IProjectFiles>
            { ["site"] = Files("""{"dependencies":{"kit":"1"}}"""), ["kit"] = Files("""{"name":"kit"}"""), ["press"] = Files("{}") });
        var report = new ProjectMap(read).Report("site")!;
        EdgeKey Edge(string provider, string kind, string key) => new("site", provider, new(kind, key));
        Assert.Null(report.Refusal(Edge("kit", "package", "npm/kit"), CorrectionAct.Reject));
        Assert.Null(report.Refusal(Edge("press", "schema", "paper-size"), CorrectionAct.Add));
        Assert.Contains("not available", report.Refusal(Edge("kit", "package", "npm/kit"), CorrectionAct.Add));
        Assert.Contains("ecosystem", report.Refusal(Edge("kit", "package", "kit"), CorrectionAct.Add));
        Assert.Contains("another repository", report.Refusal(Edge("site", "schema", "paper-size"), CorrectionAct.Add));
        Assert.Contains("kind", report.Refusal(Edge("press", "smell", "ink"), CorrectionAct.Add));

        var added = new Correction(CorrectionAct.Add, Edge("press", "schema", "paper-size"), "They print what we lay out.", "person");
        var rejected = new Correction(CorrectionAct.Reject, Edge("kit", "package", "npm/kit"), "Only its name is the same.", "person");
        var corrected = new ProjectMap(read, [added, rejected]);
        Assert.Equal(["press", "site"], corrected.Report("press")!.Affected);
        Assert.Equal(["site", "press"], corrected.Report("site")!.Affected);
        Assert.Equal(["restore", "pin"], corrected.Report("site")!.Uses.Single(edge => edge.Key == rejected.Edge).Actions().OrderDescending());
    }
}
