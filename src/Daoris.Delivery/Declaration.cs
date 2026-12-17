using System.Text;
using System.Text.Json;
using Daoris.Copies;

namespace Daoris.Delivery;

public sealed record Check(string Name, string? Run, int Minutes, string? Role = null, string? Scope = null)
{
    public static Check[] Declared(string? text)
    {
        try { return Declaration.Parse(text).Checks; }
        catch (DeclarationRefused error) { throw new JsonException(error.Message, error); }
    }

    internal string Key => JsonSerializer.Serialize(new[] { Name, Scope });

    // Split at whitespace outside double quotes. Preserve an empty quoted argument.
    internal string[] Arguments()
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var quoted = false;
        var started = false;
        foreach (var c in Run!)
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

sealed record Declaration(Check[] Checks, int Tries, string? Land, MergeRules Rules, bool Disabled)
{
    sealed record Entry(string Name, string? Run, string? Role, int? Minutes, string[]? Readings);
    sealed record Section(JsonElement? Readers, int? Tries, string? Land, bool? AutoLand,
        string[]? Generated, Dictionary<string, string>? Records);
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
            if (entry.Run is not null && entry.Role is not null ||
                string.IsNullOrWhiteSpace(entry.Run) && string.IsNullOrWhiteSpace(entry.Role))
                throw new DeclarationRefused($"Check {entry.Name} needs exactly one of run and role.");
            // The largest squeezed bound (three spans) must still fit a clock timer.
            if (entry.Minutes is <= 0 or > 23860) throw new DeclarationRefused($"Give {entry.Name} 1 to 23860 minutes.");
            if (entry.Readings is { } scopes && (entry.Role is null || scopes.Length == 0 ||
                scopes.Any(string.IsNullOrWhiteSpace) || scopes.Distinct().Count() != scopes.Length))
                throw new DeclarationRefused($"Give {entry.Name} distinct nonempty readings on a role only.");
            if (entry.Role is not null)
            {
                foreach (var scope in entry.Readings ?? [entry.Name])
                    checks.Add(new(entry.Name, null, entry.Minutes ?? 15, entry.Role, scope));
                continue;
            }
            var check = new Check(entry.Name, entry.Run, entry.Minutes ?? 15);
            check.Arguments();
            checks.Add(check);
        }
        var delivery = root?.Delivery;
        var rules = new MergeRules(delivery?.Generated ?? [], delivery?.Records ?? []);
        if (rules.Invalid() is { } reason) throw new DeclarationRefused(reason);
        if (delivery?.Land is { } command) new Check("delivery.land", command, 30).Arguments();
        else if (delivery?.AutoLand == true) throw new DeclarationRefused("Declare delivery.land before enabling it.");
        var disabled = delivery is { Land: not null, AutoLand: false };
        return new([.. checks], tries, disabled ? null : delivery?.Land, rules, disabled);
    }
}
