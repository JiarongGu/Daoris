namespace Daoris.Testing;

/// <summary>A folder of a test's own in the worktree's ignored fixtures.</summary>
public sealed class Scratch : IDisposable
{
    public string Path { get; }

    public Scratch(string prefix = "")
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(System.IO.Path.Combine(root, "Daoris.Rebuild.slnx")))
            root = System.IO.Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("No worktree above test output");
        Path = Directory.CreateDirectory(System.IO.Path.Combine(root, "_fixtures", $"{prefix}{Guid.NewGuid():N}")).FullName;
    }

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
