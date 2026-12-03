using System.Reflection;
using System.Text.Json;
using Xunit;

namespace Daoris.Work.Tests;

public class WordsTests
{
    [Fact]
    public void Every_key_the_unit_names_is_in_the_catalogue_in_both_languages()
    {
        var assembly = typeof(WorkWords).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Words.json", StringComparison.Ordinal)))!;
        var catalogue = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(stream)!;
        var named = typeof(WorkWords).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!).Where(k => !k.EndsWith('.')).ToList();
        var missing = named.Where(k => !catalogue.TryGetValue(k, out var t) || t.Keys.Order().SequenceEqual(["en", "zh"]) is false).ToList();
        Assert.True(missing.Count == 0, string.Join(", ", missing));
    }
}
