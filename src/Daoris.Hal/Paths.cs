namespace Daoris.Hal;

/// <summary>A system's spelling of a path, at its own door: the value above the platform is one printed form
/// (<see cref="FilePath"/>); a system reads and writes its own, and says whether its names fold case.</summary>
public interface IPaths
{
    /// <summary>An absolute path in the system's own spelling, as a value; what names no absolute place is refused with
    /// an <see cref="ArgumentException"/>, as <see cref="FilePath.Parse"/> refuses it.</summary>
    FilePath FromSystem(string text);

    /// <summary>The value in the spelling a program of the system reads; a value the system cannot carry is refused.</summary>
    string ToSystem(FilePath path);

    /// <summary>Whether the system's names fold case: two values differing only in case may be one file.</summary>
    bool FoldsCase { get; }
}
