using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The paths contract for a system that spells a path as the value prints, for the layers above to test on; whether
/// its names fold case is the test's to set.</summary>
public sealed class MemoryPaths : IPaths
{
    public bool FoldsCase { get; set; }

    public FilePath FromSystem(string text) => FilePath.Parse(text);

    public string ToSystem(FilePath path) => path.Text;
}
