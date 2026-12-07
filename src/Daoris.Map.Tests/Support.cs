using System.Diagnostics;
using Daoris.Copies;
using Daoris.Kernel;
using Slots = Daoris.Copies.Copies;

namespace Daoris.Map.Tests;

sealed class FakeClock : IClock
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
}

/// <summary>Registered repositories made with the plain git command line, one real Copies over them, and the folders a map keeps its snapshot and corrections in.
/// <see cref="Open"/> makes a map as a host start would: a new one over the same folders.</summary>
sealed class Workspace : IDisposable
{
    readonly Dictionary<string, string> folders = [];
    public string Root { get; }
    public readonly FakeClock Clock = new();
    public readonly Slots Copies;

    public Workspace()
    {
        var up = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(up, "Daoris.Rebuild.slnx"))) up = Path.GetDirectoryName(up)!;
        Root = Path.Combine(up, "_fixtures", "map-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Root);
        Copies = new Slots(new CopiesOptions(r => folders[r.Value], Sub("slots"), Sub("copy-state")) { Scheduler = new Scheduler(new Kernel.Tests.TestMachine(), Clock) });
    }

    public string Sub(string name) => Path.Combine(Root, name);
    public static RepoId Id(string name) => new(name);

    /// <summary>A repository on `main` holding these files (a path with `/`, its text) in one commit.</summary>
    public string Add(string name, params (string Path, string? Text)[] files)
    {
        folders[name] = Sub("repos/" + name);
        Directory.CreateDirectory(folders[name]);
        foreach (var setting in new[] { new[] { "init", "-q", "-b", "main" }, ["config", "user.name", "t"], ["config", "user.email", "t@example.invalid"], ["config", "commit.gpgsign", "false"], ["config", "core.autocrlf", "false"] }) Git(name, setting);
        return Commit(name, "first", files);
    }

    /// <summary>One more commit on the line: each file written (a null text removes it); returns the commit.</summary>
    public string Commit(string name, string message, params (string Path, string? Text)[] files)
    {
        foreach (var (path, text) in files)
        {
            var at = Path.Combine(folders[name], path);
            if (text is null) File.Delete(at);
            else { Directory.CreateDirectory(Path.GetDirectoryName(at)!); File.WriteAllText(at, text); }
        }
        Git(name, "add", "-A");
        Git(name, "commit", "-q", "-m", message);
        return Git(name, "rev-parse", "HEAD").Trim();
    }

    public string Blob(string name, string path) => Git(name, "rev-parse", $"HEAD:{path}").Trim();

    /// <summary>A registered repository whose folder is not there.</summary>
    public void Register(string name) => folders[name] = Sub("repos/" + name);

    /// <summary>The line renamed: a repository with no `main`.</summary>
    public void Rename(string name, string to) => Git(name, "branch", "-m", "main", to);

    public RepositoryMap Open(IReadOnlyList<string>? kinds = null, IReadOnlyDictionary<string, int>? versions = null, ISnapshots? snapshots = null) =>
        new(new MapOptions(snapshots ?? Copies, () => [.. folders.Keys.Order().Select(Id)], Sub("map"), Clock)
        {
            Kinds = kinds ?? RepositoryMap.StarterKinds, Versions = versions ?? Readers.Versions, Scrub = text => text.Replace(Root, "<root>"),
        });

    string Git(string name, params string[] args)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = folders[name], RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var variable in info.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(variable);
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new TimeoutException($"git {string.Join(' ', args)}"); }
        return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', args)}: {error.Result}");
    }

    public void Dispose()
    {
        Copies.Dispose();
        try { Directory.Delete(Root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Counts what a map asks of git, to show what a query does not.</summary>
sealed class CountingSnapshots(ISnapshots inner) : ISnapshots
{
    public int Tips, Files, Texts;
    public Action? OnText;
    public int All => Tips + Files + Texts;
    public Task<string?> TipAsync(RepoId repo, string line, CancellationToken ct) { Interlocked.Increment(ref Tips); return inner.TipAsync(repo, line, ct); }
    public Task<IReadOnlyList<SnapshotFile>> FilesAsync(RepoId repo, string commit, CancellationToken ct) { Interlocked.Increment(ref Files); return inner.FilesAsync(repo, commit, ct); }
    public Task<string> TextAsync(RepoId repo, string blob, CancellationToken ct) { Interlocked.Increment(ref Texts); OnText?.Invoke(); return inner.TextAsync(repo, blob, ct); }
}

/// <summary>The two worked cases, all names generic: a web stack of three repositories and a game of two.</summary>
static class Cases
{
    /// <summary>The API provides a client package, a spec and (declared) an image; the web app consumes the package, the spec (declared), a package that only looks like it, and one nobody provides;
    /// the infrastructure's compose file runs the API's image by the name it declares, once more under a registry's name (a different name: no edge), and a database image nobody provides.</summary>
    public static void WebStack(Workspace w)
    {
        w.Add("api", ("package.json", "{\n  \"name\": \"@shop/client\",\n  \"version\": \"1.4.0\"\n}\n"),
            ("openapi.yaml", "openapi: 3.0.3\ninfo:\n  title: Shop API\n  version: \"1.4\"\npaths: {}\n"),
            ("daoris.json", "{\n  \"provides\": [\n    { \"kind\": \"infra\", \"key\": \"image/shop-api\" }\n  ]\n}\n"),
            ("src/main.go", "package main\n"));
        w.Add("web", ("package.json", "{\n  \"name\": \"shop-web\",\n  \"dependencies\": {\n    \"@shop/client\": \"^1.4.0\",\n    \"@shop/clients\": \"^1.0.0\",\n    \"left-pad\": \"1.3.0\"\n  }\n}\n"),
            ("daoris.json", "{\n  \"consumes\": [\n    { \"kind\": \"api\", \"key\": \"Shop API\" }\n  ]\n}\n"));
        w.Add("infra", ("compose.yaml", "services:\n  api:\n    image: registry.example.test/shop/shop-api:1.4\n  worker:\n    image: shop-api:1.4\n  db:\n    image: postgres:16\n"));
    }

    /// <summary>The engine provides a shader bundle (declared) and the game consumes it and references the engine's project from another repository; the game provides a save format the engine's converter consumes.
    /// The kinds `asset` and `save` are the workspace's own.</summary>
    public static readonly string[] GameKinds = [.. RepositoryMap.StarterKinds, "asset", "save"];

    public static void Game(Workspace w)
    {
        w.Add("engine", ("src/Engine/Engine.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n"),
            ("daoris.json", "{\n  \"provides\": [{ \"kind\": \"asset\", \"key\": \"shader-bundle\" }],\n  \"consumes\": [{ \"kind\": \"save\", \"key\": \"player-save\" }]\n}\n"));
        w.Add("game", ("src/Game/Game.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <ProjectReference Include=\"..\\..\\..\\engine\\src\\Engine\\Engine.csproj\" />\n    <ProjectReference Include=\"..\\Rules\\Rules.csproj\" />\n    <PackageReference Include=\"Some.Library\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n"),
            ("daoris.json", "{\n  \"provides\": [{ \"kind\": \"save\", \"key\": \"player-save\" }],\n  \"consumes\": [{ \"kind\": \"asset\", \"key\": \"shader-bundle\" }]\n}\n"));
    }
}
