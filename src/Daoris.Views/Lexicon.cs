using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The words of every unit's catalogue (each unit's embedded `Words.json`, in English and Chinese), so Views can match what the owner types against what the
/// owner reads, in the reader's language. The window translates its own chrome; this only reads it, to match. The host reads the catalogues once and hands them over.</summary>
public sealed class Lexicon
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
        foreach (var part in text.Words.Parts ?? new Dictionary<string, Words>()) sentence = sentence.Replace("{" + part.Key + "}", Say(Text.Of(part.Value.Key, part.Value.Args), lang), StringComparison.Ordinal);
        foreach (var arg in text.Words.Args ?? new Dictionary<string, string>()) sentence = sentence.Replace("{" + arg.Key + "}", arg.Value, StringComparison.Ordinal);
        return sentence;
    }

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
