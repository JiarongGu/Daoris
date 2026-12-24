using System.Collections.Immutable;

namespace Daoris.Driver;

/// <summary>The names the offered doors carry in a maker's tool list, each with its door. Makers accept letters, digits, `_` and `-` up to 64 characters,
/// and Claude Code rewrites any other character itself. A legal name stays as written, so a brief can name it. Another keeps what it can and never takes
/// a name already in use.</summary>
public static class WireNames
{
    const int Longest = 64;

    static bool Legal(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';

    public static ImmutableSortedDictionary<string, string> Of(IEnumerable<string> doors)
    {
        var names = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        var legal = doors.ToLookup(door => door.Length is > 0 and <= Longest && door.All(Legal));
        foreach (var door in legal[true]) names.Add(door, door);
        foreach (var door in legal[false].Order(StringComparer.Ordinal))
        {
            var written = new string([.. door.Select(c => Legal(c) ? c : '_')]);
            var name = written.Length > Longest ? written[..Longest] : written;
            for (var n = 2; name.Length == 0 || names.ContainsKey(name); n++)
                name = written[..Math.Min(written.Length, Longest - 1 - $"{n}".Length)] + $"_{n}";
            names.Add(name, door);
        }
        return names.ToImmutable();
    }
}
