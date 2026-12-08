namespace Daoris.Testing;

public static class Category
{
    public const string Name = "Category";
    public const string Process = "Process";
}

/// <summary>A folder of a test's own under the test output's `scratch`, removed with it as far as it will go (a repository's objects are read-only, and a
/// process still in one holds it).</summary>
public sealed class Scratch : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "scratch", Guid.NewGuid().ToString("N"));

    public Scratch() => Directory.CreateDirectory(Path);

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
