using System.Text.Json;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The words of every unit's catalogue (each unit's embedded `Words.json`, in English and Chinese), so Views can match what the owner types against what the
/// owner reads, in the reader's language. The window translates its own chrome; this only reads it, to match.</summary>
static class Lexicon
{
    static readonly object gate = new();
    static int loaded = -1;
    static Dictionary<string, Dictionary<string, string>> words = [];

    static Dictionary<string, Dictionary<string, string>> Words()
    {
        lock (gate)
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic).ToList();
            if (assemblies.Count == loaded) return words;
            var merged = new Dictionary<string, Dictionary<string, string>>();
            foreach (var assembly in assemblies)
                foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith("Words.json", StringComparison.Ordinal)))
                {
                    using var stream = assembly.GetManifestResourceStream(name)!;
                    foreach (var entry in JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream) ?? []) merged[entry.Key] = entry.Value;
                }
            loaded = assemblies.Count;
            return words = merged;
        }
    }

    /// <summary>A text as the reader of `lang` reads it: authored as written, chrome in its sentence (its key when no catalogue holds it).</summary>
    public static string Say(Text text, string lang)
    {
        if (text.Authored is { } written) return written;
        var key = text.Words!.Key;
        var sentence = Words().TryGetValue(key, out var each) && each.TryGetValue(lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : "en", out var said) ? said : key;
        foreach (var arg in text.Words.Args ?? new Dictionary<string, string>()) sentence = sentence.Replace("{" + arg.Key + "}", arg.Value, StringComparison.Ordinal);
        return sentence;
    }
}
