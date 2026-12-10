namespace Daoris.Hal;

/// <summary>A system's spelling of a path, at its own door: the value above the platform is one printed form
/// (<see cref="FilePath"/>); a system reads and writes its own.</summary>
public interface IPaths
{
    /// <summary>An absolute path in the system's own spelling, as a value; what names no absolute place is refused with
    /// an <see cref="ArgumentException"/>, as <see cref="FilePath.Parse"/> refuses it.</summary>
    FilePath FromSystem(string text);

    /// <summary>The value in the spelling a program of the system reads; a value a program would read as another place, or
    /// the system cannot carry, is refused.</summary>
    string ToSystem(FilePath path);
}
