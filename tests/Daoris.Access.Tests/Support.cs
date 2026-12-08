using Daoris.Kernel;

namespace Daoris.Access.Tests;

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp, and a policy over it with the actors that write to it.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }
    public Actors Actors { get; }

    public Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        Path = System.IO.Path.Combine(root, "_fixtures", "access-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
        Actors = new Actors(System.IO.Path.Combine(Path, "actors"), new FakeClock());
    }

    public Gate Policy(FakeClock? clock = null) => new(Path, clock ?? new FakeClock(), _ => true, new Area());

    public Actor Root => Actors.Root;

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
