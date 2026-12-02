using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The words of every unit's catalogue (each unit's embedded `Words.json`, in English and Chinese), so Views can match what the owner types against what the
/// owner reads, in the reader's language. The window translates its own chrome; this only reads it, to match. The host reads the catalogues once and hands them over.</summary>
public sealed partial class Lexicon
{
    readonly Dictionary<string, Dictionary<string, string>> words;
    readonly ConcurrentDictionary<(string Id, string Lang), (long Version, string Text)> searched = new();

    Lexicon(Dictionary<string, Dictionary<string, string>> words) => this.words = words;

    /// <summary>The catalogues embedded in `assemblies`, read once: a key a later assembly repeats takes its words.</summary>
    public static Lexicon Of(IEnumerable<Assembly> assemblies)
    {
        var merged = new Dictionary<string, Dictionary<string, string>>();
        foreach (var assembly in assemblies)
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith("Words.json", StringComparison.Ordinal)))
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                foreach (var entry in JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream) ?? []) merged[entry.Key] = entry.Value;
            }
        return new Lexicon(merged);
    }

    /// <summary>A text as the reader of `lang` reads it: authored as written, chrome in its sentence (its key when no catalogue holds it).</summary>
    public string Say(Text text, string lang)
    {
        if (text.Authored is { } written) return written;
        var key = text.Words!.Key;
        var sentence = words.TryGetValue(key, out var each) && each.TryGetValue(lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : "en", out var said) ? said : key;
        var (args, parts, times) = (text.Words.Args, text.Words.Parts, text.Words.Times);
        // One pass: a place takes its part said in its own sentence (with its own parts, an actor's role), else its argument, and what was put in is never read for places again.
        return Place().Replace(sentence, m => parts is not null && parts.TryGetValue(m.Groups[1].Value, out var part) ? Say(new Text(part, null), lang)
            : times is not null && times.TryGetValue(m.Groups[1].Value, out var at) ? (lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? at.LocalDateTime.ToString("yyyy年M月d日 HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                : at.LocalDateTime.ToString("MMM d, yyyy, h:mm tt", System.Globalization.CultureInfo.InvariantCulture))   // as the page draws a time: the day and the clock, local, in the reader's language
            : args is not null && args.TryGetValue(m.Groups[1].Value, out var arg) ? arg : m.Value);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\{(\w+)\}")]
    private static partial System.Text.RegularExpressions.Regex Place();

    /// <summary>What a row is matched on, its title and detail as the reader reads them: kept for the row's id and version, so a row that has not changed is not said again
    /// at each keystroke.</summary>
    internal string Search(Row row, string lang)
    {
        var key = (row.Id, lang);
        if (searched.TryGetValue(key, out var kept) && kept.Version == row.Version) return kept.Text;
        var text = $"{Say(row.Title, lang)} {(row.Detail is null ? "" : Say(row.Detail, lang))}";
        searched[key] = (row.Version, text);
        return text;
    }
}
