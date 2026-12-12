using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The readers of an act's attributes, which the file, program and lease acts act on alone.</summary>
static class Attributes
{
    /// <summary>The path an attribute names, parsed: the act is carried out on the parsed form; one that does not parse is refused.</summary>
    public static FilePath PathOf(Message m, string name) => FilePath.Parse(Text(m, name) ?? throw new ArgumentException($"the act names no {name}"));

    /// <summary>An attribute, none where absent; one of another kind is refused.</summary>
    public static string? Text(Message m, string name) => m.Attrs[name] switch { null => null, Value.Text t => t.V, _ => throw new ArgumentException($"{name} is a text") };

    public static double? Number(Message m, string name) => m.Attrs[name] switch { null => null, Value.Number n => n.V, _ => throw new ArgumentException($"{name} is a number") };

    /// <summary>A number that must be whole, below the bound given in size.</summary>
    public static long? Whole(Message m, string name, long most) =>
        Number(m, name) is not { } n ? null : n == Math.Floor(n) && Math.Abs(n) < most ? (long)n : throw new ArgumentException($"{name} is a whole number");

    public static ImmutableArray<string> Texts(Message m, string name) =>
        m.Attrs[name] switch { null => [], Value.Texts l => l.V, _ => throw new ArgumentException($"{name} is a list of texts") };

    /// <summary>The consumer an act's events are about: the one its `tell` names, or its asker.</summary>
    public static long Told(Message m, long asker) => Whole(m, HalProtocol.AttrNames.Tell, long.MaxValue) ?? asker;
}
