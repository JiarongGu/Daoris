using System.Text;
using System.Text.Json;

namespace Daoris.Delivery;

public sealed record Check(string Name, string Run, int Minutes)
{
    // Split at whitespace outside double quotes. Preserve an empty quoted argument.
    internal string[] Arguments()
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var quoted = false;
        var started = false;
        foreach (var c in Run)
        {
            if (c == '"') { quoted = !quoted; started = true; }
            else if (char.IsWhiteSpace(c) && !quoted) { if (started) words.Add(word.ToString()); word.Clear(); started = false; }
            else { word.Append(c); started = true; }
        }
        if (quoted) throw new DeclarationRefused($"Unclosed quote in {Name}.");
        if (started) words.Add(word.ToString());
        if (words.Count == 0 || string.IsNullOrWhiteSpace(words[0])) throw new DeclarationRefused($"Name a program for {Name}.");
        return [.. words];
    }
}

sealed class DeclarationRefused(string message) : Exception(message);

sealed record Declaration(Check[] Checks, int Tries)
{
    sealed record Entry(string Name, string? Run, string? Role, int? Minutes);
    sealed record Section(JsonElement? Readers, int? Tries);
    sealed record Root(Entry[]? Checks, JsonElement? Gates, Section? Delivery);

    public static Declaration Parse(string? json)
    {
        var root = json is null ? null : JsonSerializer.Deserialize<Root>(json,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false })
            ?? throw new DeclarationRefused("Expected an object in daoris.json.");
        if (root?.Gates is not null || root?.Delivery?.Readers is not null)
            throw new DeclarationRefused("Replace gates and delivery.readers with checks using daoris apply.");
        var tries = root?.Delivery?.Tries ?? 3;
        if (tries <= 0) throw new DeclarationRefused("Give a positive delivery.tries.");
        var names = new HashSet<string>();
        var checks = new List<Check>();
        foreach (var entry in root?.Checks ?? [])
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Name)) throw new DeclarationRefused("A check or its name is empty.");
            if (!names.Add(entry.Name)) throw new DeclarationRefused($"Check {entry.Name} is declared twice.");
            if (string.IsNullOrWhiteSpace(entry.Run) == string.IsNullOrWhiteSpace(entry.Role))
                throw new DeclarationRefused($"Check {entry.Name} needs exactly one of run and role.");
            if (string.IsNullOrWhiteSpace(entry.Run)) continue;
            // The largest squeezed bound (three spans) must still fit a clock timer.
            if (entry.Minutes is <= 0 or > 23860) throw new DeclarationRefused($"Give {entry.Name} 1 to 23860 minutes.");
            var check = new Check(entry.Name, entry.Run, entry.Minutes ?? 15);
            check.Arguments();
            checks.Add(check);
        }
        return new([.. checks], tries);
    }
}
