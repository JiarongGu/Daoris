namespace Daoris.Extension;

/// <summary>The start an extension joins: this Daoris's home in the platform's printed form, and the one clock that times the
/// whole system.</summary>
public sealed record Start(string Home, TimeProvider Clock);

/// <summary>A public class with a public constructor that takes part in the start. The build brings some and each native plugin
/// brings its own. It implements <see cref="IExtension{T}"/> once for each contract it extends, so one plugin can be a driver, a
/// platform and several services at once, or none of the first two. What it does beyond these contracts it does as a service,
/// under message kinds of its own.</summary>
public interface IExtension;

/// <summary>Extends one contract the system is assembled from. T is that contract as its own layer declares it: `IPlatform`,
/// or a list of model drivers, package formats, kernel services or window displays.</summary>
public interface IExtension<T> : IExtension
{
    /// <summary>Given what stands so far, return what stands next: the same with one more, a wrapper around it, or a
    /// replacement. Called once in a process, after the home is held and before its record opens; again only where an extension whose
    /// change may be in `current` failed since, and what was returned before is then dropped.</summary>
    T Extend(T current, Start start);
}

/// <summary>Reads extensions that are written rather than compiled: a folder with this file in it and no code of its own. The build brings one reader for
/// each kind of file. The host copies, lists, switches and removes such a folder as it does every extension, and asks the reader what it is.</summary>
public interface IDescription : IExtension
{
    /// <summary>The file's name, directly in the folder.</summary>
    string File { get; }

    /// <summary>What the text describes. It starts nothing. A FormatException says what the person has to change.</summary>
    Described Read(string text);
}

/// <summary>A described extension: the name and version it is listed under, and the parts that take its turns.</summary>
public sealed record Described(string Name, string Version, IReadOnlyList<IExtension> Parts);
