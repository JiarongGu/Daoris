using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The window's words as the owner reads them (route slice 11): every catalogue of every unit and the page's two locales, read from the source tree.</summary>
public class WordsTests
{
    static readonly string Src = Path.Combine(Root(), "src");

    static string Root()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Daoris.Rebuild.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    /// <summary>Every entry of every catalogue: its file, key, English and Chinese.</summary>
    static IEnumerable<(string File, string Key, string En, string Zh)> Entries()
    {
        foreach (var file in Directory.GetFiles(Src, "Words.json", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f))!.StartsWith("Daoris.", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
            foreach (var (key, texts) in JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(file))!)
                yield return (Path.GetFileName(Path.GetDirectoryName(file))!, key, texts["en"], texts["zh"]);
        var locales = Path.Combine(Src, "Daoris.Page", "locales");
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(locales, "en.json")))!;
        var zh = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(locales, "zh-Hans.json")))!;
        Assert.Equal(en.Keys.Order(), zh.Keys.Order());   // every page key has both languages
        foreach (var (key, text) in en) yield return ("Page", key, text, zh[key]);
    }

    static readonly string[] Proper = ["Claude Code", "Claude", "Codex", "ChatGPT", "Anthropic", "OpenAI", "Git", "GitHub", "DeepSeek", "Daoris", "daoris.json", "Shenora"];

    [Fact]
    public void Every_key_holds_both_languages_and_no_chinese_sentence_holds_an_english_word_outside_its_arguments_and_the_product_names()
    {
        var entries = Entries().ToList();
        Assert.All(entries, e => { Assert.False(string.IsNullOrWhiteSpace(e.En), e.Key); Assert.False(string.IsNullOrWhiteSpace(e.Zh), e.Key); });
        var names = new Regex(string.Join("|", Proper.OrderByDescending(p => p.Length).Select(Regex.Escape)));
        var stray = entries.Select(e => (e.Key, Left: names.Replace(Regex.Replace(e.Zh, @"\{\w+\}", " "), " ")))
            .Where(e => Regex.IsMatch(e.Left, "[A-Za-z]{2,}")).Select(e => $"{e.Key}: {e.Left.Trim()}").ToList();
        Assert.Empty(stray);
    }

    [Fact]
    public void No_window_string_keeps_a_word_the_owner_cannot_read()
    {
        var entries = Entries().ToList();
        // A session is a session; root is you; a role is filled by one who takes it; a request goes to your rules; the agents are named once.
        var retiredEn = new Regex(@"\b(line|lines|part|parts|root|holder|holders|cast|casting|harness|judge|reader|host|panel|owner|nobody is cast)\b|delivery unit|claude-code|codex-acp", RegexOptions.IgnoreCase);
        var retiredZh = new Regex("这条线|该线|本线|持有者|担当者|人选|所有者|主人|交付单元|主机|裁决者|运行模式|指派|一段|下一段|第 \\{part\\} 段");
        var found = entries.SelectMany(e => new[] { (e.Key, Word: retiredEn.Match(e.En).Value), (e.Key, Word: retiredZh.Match(e.Zh).Value) }).Where(x => x.Word.Length > 0).Select(x => $"{x.Key}: {x.Word}").Distinct().ToList();
        Assert.Empty(found);
    }
}
