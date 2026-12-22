using Daoris.Hal;

namespace Daoris.Testing;

/// <summary>The paths contract for a system that spells a path as the value prints, for the layers above to test on.</summary>
public sealed class MemoryPaths(StringComparer? folders = null) : IPaths
{
    public StringComparer FolderComparer => folders ?? StringComparer.Ordinal;

    public FilePath FromSystem(string text) => FilePath.Parse(text);

    public string ToSystem(FilePath path) => path.Text;
}
