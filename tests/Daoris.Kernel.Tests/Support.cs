using Daoris.Kernel;

namespace Daoris.Kernel.Tests;

static class Category
{
    public const string Name = "Category";
    public const string Process = "Process";
}

sealed class Scratch : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(AppContext.BaseDirectory, "scratch", Guid.NewGuid().ToString("N"));

    public Scratch() => Directory.CreateDirectory(Path);

    public string Sub(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (IOException) { }
    }
}
