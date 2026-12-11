using System.Collections.Immutable;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The readers of an act's attributes, which the file acts and the program acts both act on alone.</summary>
static class Attributes
{
    /// <summary>The path an attribute names, refused unless it parses and is written in its one printed form: the form the gate read is the form acted on.</summary>
    public static FilePath PathOf(Message m, string name)
    {
        var text = Text(m, name) ?? throw new ArgumentException($"the act names no {name}");
        var path = FilePath.Parse(text);
        return path.Text == text ? path : throw new ArgumentException($"'{text}' is not written in its one printed form, '{path}'");
    }

    /// <summary>An attribute as the gate read it, none where absent; one of another kind is refused, the act not being what a rule read.</summary>
    public static string? Text(Message m, string name) => m.Attrs[name] switch { null => null, Value.Text t => t.V, _ => throw new ArgumentException($"{name} is a text") };

    public static double? Number(Message m, string name) => m.Attrs[name] switch { null => null, Value.Number n => n.V, _ => throw new ArgumentException($"{name} is a number") };

    public static ImmutableArray<string> Texts(Message m, string name) =>
        m.Attrs[name] switch { null => [], Value.Texts l => l.V, _ => throw new ArgumentException($"{name} is a list of texts") };
}
