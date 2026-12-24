# 164. What projects need from one another, for any reader

A person asks for the lighthouse to be redrawn. The pictures are in one folder, the book that shows them in another and the shop's site in a
third. Whoever takes the job should know whom it reaches before starting, whatever the projects are made of and wherever they are kept.
Daoris answered that for registered Git repositories only, from inside one service. This serves goals 1, 2, 5 and 9 in
[the purpose](../purpose.md) and goes on from [Map](33-map.md), whose model of surfaces, halves and evidence it keeps.

## Who does what

| Project | Has |
| --- | --- |
| [Daoris.Map.Analysis](../../src/Packages/Daoris.Map.Analysis/ProjectAnalysis.cs) | Reading files, a project's own declaration, reading again only what changed, matching, corrections, the question a brief asks, and pages. It knows no kernel, no Hal and no Git |
| [Daoris.Map.Facts](../../src/Packages/Daoris.Map.Facts/RepositoryMap.cs) | The names and shapes of Map's facts, and the map they add up to for each workspace |
| [Daoris.Map](../../src/Daoris.Map/MapService.cs) | The service: following main lines through Hal, batches, the three doors, who may ask, and what goes on the record |
| [Daoris.Repositories](146-repositories.md) | Commits and their watches, as before. [CommitFiles](../../src/Daoris.Map/CommitFiles.cs) gives them to the analysis |

Views, Work and its service now reference the facts alone. The registration of a repository and the names of the two settings facts moved to
`Daoris.Configuration.Protocol`, so that a reader of the record needs no settings service.

## Ask about any folders

```csharp
using Daoris.Map;

var projects = new Dictionary<string, IProjectFiles>
{
    ["art"] = new TextFiles(artTexts),      // path and text of each file
    ["book"] = new TextFiles(bookTexts),
};
var analysis = new ProjectAnalysis();
var read = await analysis.ReadAsync(projects);
var report = new ProjectMap(read).Report("art", "Redraw the lighthouse at dusk.")!;
// report.Affected: art, book. report.UsedBy: each edge with file, line and content id on both sides
```

Keep what `ReadAsync` returned and pass it as `kept` the next time, with the projects that may have moved as `asked`. Only files with another
id are read. `ProjectRead` is plain data and can be stored as JSON.

`TextFiles` is for texts already in memory. For a large folder, a store or an archive implement
[IProjectFiles](../../src/Packages/Daoris.Map.Analysis/ProjectFiles.cs): what version it stands at, which files that has, each with an id, and
the texts behind some ids. Only files a reader claims are asked for.

A project says what no reader can see in the `daoris.json` at its root, as [before](33-map.md#where-halves-come-from): `map.kinds`,
`map.exclude`, `provides` and `consumes`. [The example engine](../../examples/engine/daoris.json) offers its chunk format as an `asset`,
a kind of its own, and [the game](../../examples/game/daoris.json) uses it.

## Read a format of your own

```csharp
sealed class Chapters : IFileReader
{
    public string Name => "chapter";
    public int Version => 1;                // raise it when the same file would say something else
    public bool Claims(string path) => path.EndsWith(".md");
    public Findings Read(string path, string text) => ...;   // halves with their lines; throw Unreadable for a file it cannot take whole
}
var analysis = new ProjectAnalysis(new([.. Readers.Starters, new Chapters()]), TimeProvider.System);
```

A reader used to be spread over three places: which paths it claims, its version and a switch. It is one class now. The first one that claims a path reads it.

## Follow it as a plugin

Give a [`RepositoryMap`](../../src/Packages/Daoris.Map.Facts/RepositoryMap.cs) from Daoris.Map.Facts every fact whose kind is in `RepositoryMap.Watched`, from the
start of the record and in order. `Impact(repository, workspace, brief)` tells whom a change reaches, and `Full` the whole report. A service gets the
record through [Extension.Services](144-extension-consumers.md). To refresh or to correct, send the requests in
[MapProtocol](../../src/Packages/Daoris.Map.Facts/Protocol.cs). The gate judges them like anyone's.

## YAML as people write it

The own YAML reader took block mappings and plain values only, and refused the whole file at the first list, anchor or flow mapping. A compose file
with `ports:` or an OpenAPI file with `servers:` has a list. So nearly every real one was shown as unreadable, and its images and API joined nothing.
[One test](../../tests/Packages/Daoris.Map.Analysis.Tests/ReaderTests.cs) holds such a file. It failed before the change with
*line 1 uses an anchor, an alias or a merge key*.

YamlDotNet reads the format now. What stays ours is small: a merge key's values with the line each is written on, one document to a file, and a bound of
64 levels, as for JSON. An image that is no plain name, or carries a tag such as `!reset`, still makes the file unreadable rather than half read.
Both YAML readers have a new version, so the next start reads those files again.

## Decided, with what was rejected

- **YamlDotNet, not a larger reader of our own.** Lists, flow style, anchors and block text are most of the format. Note 33 had avoided a package. The price of
  that was the files above.
- **Two packages.** One would bring the kernel and SQLite to a tool that wants to read three folders. Leaving the map of the facts in the service would bring
  settings, Git and Hal to a plugin that wants to show a list.
- **The caller gives the files.** Opening folders here would be a second way to the disk beside Hal, with its own links, limits and races.
- **A correction is judged where the report is.** `MapReport.Refusal` was in the door. Another host would have had to write the rules again.
- **The facts stay as they were.** No name, body or door changed. A home reads on.
- **Plugins do not yet add a reader to Daoris's own Map.** What a reader found is kept with its name and version, so one that comes and goes with a plugin would
  read every repository again each time. A plugin runs its own analysis meanwhile.

## Verification

[The package's tests](../../tests/Packages/Daoris.Map.Analysis.Tests/AnalysisTests.cs) reference the package alone. A book, its pictures and a site are
joined without a repository, with a reader of the test's own. Then a chapter changes, a kind is added and a drive goes away, and the test counts what is
read each time. The service's tests, over a stand-in and over real Git, passed with only names changed in them.

A console program outside the solution took both packages from a packed feed and read four real folders of this repository:

| Folder | Files | Read | Found |
| --- | --- | --- | --- |
| `examples/engine` | 4 | 2 | Its `asset chunk-format` is used by the game, `daoris.json:6` to `daoris.json:7`. Neither has code |
| `examples/game` | 4 | 2 | Uses that one |
| `src` | 2008 | 51 | Used by Daybook |
| `examples/extensions/Daoris.Example.Daybook` | 7 | 2 | Uses five of the packages in `src`, each with file and line on both sides |

*Change chunk-format to hold two layers.* reached the engine and the game. A second reading of all four read no file. The same readings, given to
`RepositoryMap` as facts, gave the same two names, and nothing to another workspace. The whole run took 0.7 s. The program's folders are its own
`IProjectFiles`, and it added a reader for the entries' names.

```sh
dotnet test tests/Packages/Daoris.Map.Analysis.Tests
```

## Limits

- The map tells direct neighbours. Whom they reach in turn is another question to it.
- A brief finds a surface by its whole key. A paraphrase finds nothing.
- `ProjectMap` is one workspace at one moment. Make another after each reading.
- A compose file's `extends`, `include` and variables are not followed. An image behind a variable is a note.
- `TextFiles` holds every text it is given. Leave out what no reader claims, or implement `IProjectFiles`.
