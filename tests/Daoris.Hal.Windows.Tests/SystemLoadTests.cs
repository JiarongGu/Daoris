using Daoris.Testing;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's load, held to the load contract.</summary>
public sealed class SystemLoadTests : LoadChecks, IDisposable
{
    readonly Scratch scratch = new();

    protected override (ILoad Load, FilePath Folder) Open() => (new SystemLoad(TimeProvider.System), FilePath.Parse(scratch.Path));

    public void Dispose() => scratch.Dispose();
}
