namespace Daoris.Hal;

public interface IPaths
{
    /// <summary>Compare printed folder names for ownership on this system. FilePath values remain ordinal.</summary>
    StringComparer FolderComparer { get; }

    /// <summary>Refuses with an <see cref="ArgumentException"/> what names no absolute place, as <see cref="FilePath.Parse"/> does.</summary>
    FilePath FromSystem(string text);

    /// <summary>Refuses a value a program would read as another place, or the system cannot carry.</summary>
    string ToSystem(FilePath path);
}
