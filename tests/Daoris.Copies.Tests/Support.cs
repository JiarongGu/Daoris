namespace Daoris.Copies.Tests;

/// <summary>A scheduler over a machine that reads all the room there is: for tests that are not about the machine.</summary>
static class Quiet
{
    public static Daoris.Kernel.Scheduler Scheduler() => new(new Daoris.Kernel.Tests.TestMachine(), new FakeClock());
}

/// <summary>A folder under the worktree's ignored `_fixtures/`, never OS temp.</summary>
sealed class Scratch : IDisposable
{
    public string Path { get; }

    public Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx"))) root = System.IO.Path.GetDirectoryName(root)!;
        Path = System.IO.Path.Combine(root, "_fixtures", "copies-tests", Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Path);
    }

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
