using System.Globalization;
using System.Text;

namespace Daoris.Map;

/// <summary>Block mappings, plain or quoted scalars and comments. Refuse unsupported constructs throughout the file.</summary>
internal static class Yaml
{
    sealed record Entry(int Indent, string Key, string Value, int Line);

    static IReadOnlyList<Entry> Entries(string text)
    {
        var entries = new List<Entry>();
        var levels = new Stack<(int Indent, HashSet<string> Keys)>();
        levels.Push((0, []));
        var ended = false;
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var body = line.TrimStart(' ');
            if (body.Length == 0 || body[0] == '#' || body == "---" && entries.Count == 0) continue;
            if (body == "...") { ended = true; continue; }
            if (ended) throw new Unreadable($"line {i + 1} begins another document");
            var indent = line.Length - body.Length;
            if (indent > levels.Peek().Indent && entries.LastOrDefault() is { Value.Length: 0 }) levels.Push((indent, []));
            while (indent < levels.Peek().Indent) levels.Pop();
            if (indent != levels.Peek().Indent || body[0] == '\t') throw new Unreadable($"line {i + 1} has invalid indentation");
            if (body[0] is '-' or '[' or '{' or '?') throw new Unreadable($"line {i + 1} needs a block mapping");
            if (body[0] is '&' or '*') throw new Unreadable($"line {i + 1} uses an anchor or an alias");
            var colon = KeyEnd(body);
            if (colon <= 0) throw new Unreadable($"line {i + 1} needs a mapping key");
            var (key, value) = (Unquote(body[..colon]), body[(colon + 1)..].Trim());
            if (!levels.Peek().Keys.Add(key)) throw new Unreadable($"line {i + 1} repeats a key");
            if (key == "<<" || value.StartsWith('&') || value.StartsWith('*')) throw new Unreadable($"line {i + 1} uses an anchor, an alias or a merge key");
            if (value.Length > 0 && value[0] is '|' or '>' or '[' or '{' or '!')
                throw new Unreadable($"line {i + 1} needs a scalar or block mapping to read image or title");
            if (value.StartsWith('#')) value = "";
            entries.Add(new Entry(indent, key, Unquote(value), i + 1));
        }
        return entries;
    }

    /// <summary>Where a key's colon is: the first one followed by a space or the end, outside quotes.</summary>
    static int KeyEnd(string body)
    {
        var quote = '\0';
        for (var i = 0; i < body.Length; i++)
        {
            if (quote == '"' && body[i] == '\\') i++;
            else if (quote != '\0') { if (body[i] == quote) quote = '\0'; }
            else if (body[i] is '"' or '\'') quote = body[i];
            else if (body[i] == ':' && (i == body.Length - 1 || body[i + 1] == ' ')) return i;
        }
        return -1;
    }

    /// <summary>A scalar without its quotes, or without a trailing comment where it is plain.</summary>
    static string Unquote(string value)
    {
        value = value.Trim();
        if (value.Length > 0 && value[0] is '"' or '\'')
        {
            var text = new StringBuilder();
            for (var i = 1; i < value.Length; i++)
            {
                if (value[i] == value[0])
                {
                    if (value[i] == '\'' && i + 1 < value.Length && value[i + 1] == '\'') i++;
                    else if (value[(i + 1)..].TrimStart() is { Length: > 0 } rest && !rest.StartsWith('#')) break;
                    else return text.ToString();
                }
                if (value[0] == '"' && value[i] == '\\') text.Append(Escape(value, ref i));
                else text.Append(value[i]);
            }
            throw new Unreadable("Unsupported quoted scalar");
        }
        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        return (comment >= 0 ? value[..comment] : value).Trim();
    }

    static string Escape(string value, ref int at)
    {
        if (++at >= value.Length) throw new Unreadable("Incomplete YAML escape");
        var code = value[at];
        var digits = code switch { 'x' => 2, 'u' => 4, 'U' => 8, _ => 0 };
        if (digits == 0) return code switch
        {
            '0' => "\0", 'a' => "\a", 'b' => "\b", 't' or '\t' => "\t", 'n' => "\n", 'v' => "\v",
            'f' => "\f", 'r' => "\r", 'e' => "\u001b", ' ' or '"' or '/' or '\\' => code.ToString(),
            'N' => "\u0085", '_' => "\u00a0", 'L' => "\u2028", 'P' => "\u2029",
            _ => throw new Unreadable($"Unknown YAML escape \\{code}"),
        };
        if (at + digits >= value.Length ||
            !int.TryParse(value.AsSpan(at + 1, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var scalar) ||
            !Rune.IsValid(scalar)) throw new Unreadable("Invalid YAML character escape");
        at += digits;
        return char.ConvertFromUtf32(scalar);
    }

    /// <summary>The entries one level below the entry at `at`: those at the first deeper indent, up to the next entry that is not deeper.</summary>
    static IReadOnlyList<(Entry Entry, IReadOnlyList<Entry> Below)> Children(IReadOnlyList<Entry> all, int at)
    {
        var below = all.Skip(at + 1).TakeWhile(e => e.Indent > all[at].Indent).ToList();
        if (below.Count == 0) return [];
        var indent = below[0].Indent;
        var children = new List<(Entry, IReadOnlyList<Entry>)>();
        for (var i = 0; i < below.Count; i++)
            if (below[i].Indent == indent) children.Add((below[i], below.Skip(i + 1).TakeWhile(e => e.Indent > indent).ToList()));
        return children;
    }

    public static IReadOnlyList<Found> Spec(string text)
    {
        var all = Entries(text);
        var info = all.ToList().FindIndex(e => e is { Indent: 0, Key: "info" });
        var title = info < 0 ? null : Children(all, info).Select(c => c.Entry).FirstOrDefault(e => e.Key == "title");
        return title is null || title.Value.Length == 0 ? throw new Unreadable("it has no info.title") : [new Found(Side.Provides, new Surface("api", title.Value), title.Line)];
    }

    /// <summary>A service that builds provides the image it names (else its own name); one that only runs an image consumes it, its tag and digest cut. A name is joined to another by the same text only.</summary>
    public static IReadOnlyList<Found> Compose(string text, List<string> notes)
    {
        var all = Entries(text);
        var services = all.ToList().FindIndex(e => e is { Indent: 0, Key: "services" });
        if (services < 0) return [];
        if (all[services].Value.Length > 0) throw new Unreadable($"line {all[services].Line}: services are written in flow style");
        var found = new List<Found>();
        foreach (var (service, below) in Children(all, services))
        {
            if (service.Value.Length > 0) throw new Unreadable($"line {service.Line}: the service {service.Key} is written in flow style");
            var props = Children([service, .. below], 0).Select(c => c.Entry).ToList();
            var image = props.FirstOrDefault(p => p.Key == "image");
            if (image is { Value.Length: 0 }) throw new Unreadable($"line {image.Line} needs an image name");
            if (image is not null && image.Value.Contains('$'))
            {
                notes.Add($"line {image.Line}: the image of {service.Key} is written with a variable, so its name is not known");   // said, never read as a key
                continue;
            }
            var builds = props.Any(p => p.Key == "build");
            if (builds) found.Add(new Found(Side.Provides, new Surface("infra", "image/" + (image is null ? service.Key : ImageName(image.Value))), (image ?? service).Line));
            else if (image is not null) found.Add(new Found(Side.Consumes, new Surface("infra", "image/" + ImageName(image.Value)), image.Line));
        }
        return found;
    }

    static string ImageName(string image)
    {
        var name = image.Split('@')[0];
        var colon = name.IndexOf(':', name.LastIndexOf('/') + 1);
        return colon < 0 ? name : name[..colon];
    }
}
