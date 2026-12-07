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
        // A unit's catalogue stands at its folder's top: looked for there alone, never walked into build output, where other tests make and remove scratch folders
        var catalogues = Directory.GetDirectories(Src, "Daoris.*").Select(unit => Path.Combine(unit, "Words.json")).Where(File.Exists).ToList();
        Assert.True(catalogues.Count >= 9, $"found {catalogues.Count} unit catalogues");   // a glob that finds none would pass every rule
        foreach (var file in catalogues)
            foreach (var (key, texts) in JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(file))!)
                yield return (Path.GetFileName(Path.GetDirectoryName(file))!, key, texts["en"], texts["zh"]);
        var locales = Path.Combine(Src, "Daoris.Page", "locales");
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(locales, "en.json")))!;
        var zh = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(locales, "zh-Hans.json")))!;
        Assert.Equal(en.Keys.Order(), zh.Keys.Order());   // every page key has both languages
        foreach (var (key, text) in en) yield return ("Page", key, text, zh[key]);
    }

    static readonly string[] Proper = ["Claude Code", "Claude", "Codex", "ChatGPT", "Anthropic", "OpenAI", "Git", "GitHub", "DeepSeek", "Gemini CLI", "Gemini", "Google", "AI Studio", "Daoris", "daoris.json", "Shenora", "Windows",
        "plugin.json", "policy.json", ".lock", "check managed", "apply --plan", "apply", "origin", "git", "TypeScript", "JavaScript", "Node", "daoris", "ID", "YES", "NO", "GB", "Shift", "Enter", "Esc", "Alt", "Left", "Right"];   // product, file, command and key names; never a plain English word

    [Fact]
    public void Every_key_holds_both_languages_and_no_chinese_sentence_holds_an_english_word_outside_its_arguments_and_the_product_names()
    {
        var entries = Entries().ToList();
        Assert.All(entries, e => { Assert.False(string.IsNullOrWhiteSpace(e.En), e.Key); Assert.False(string.IsNullOrWhiteSpace(e.Zh), e.Key); });
        string Bare(string zh) => Proper.OrderByDescending(p => p.Length).Aggregate(Regex.Replace(zh, @"\{\w+\}", " "), (said, name) => said.Replace(name, " ", StringComparison.Ordinal));
        var stray = entries.Select(e => (e.Key, Left: Bare(e.Zh)))
            .Where(e => Regex.IsMatch(e.Left, "[A-Za-z]{2,}")).Select(e => $"{e.Key}: {e.Left.Trim()}").ToList();
        Assert.True(stray.Count == 0, string.Join("; ", stray));
    }

    [Fact]
    public void Every_chinese_string_spaces_latin_letters_digits_and_arguments_from_chinese_and_never_spaces_full_width_punctuation()
    {
        const string Han = @"[㐀-䶿一-鿿]", Latin = @"(?:[A-Za-z0-9]|\{\w+\})", Wide = @"[　-〿！-／：-＠［-｀｛-･“”‘’]";
        var unspaced = new Regex($"{Han}{Latin}|{Latin}{Han}");
        var padded = new Regex($" {Wide}|{Wide} ");
        var found = Entries().Where(e => unspaced.IsMatch(e.Zh) || padded.IsMatch(e.Zh)).Select(e => $"{e.Key}: {e.Zh}").ToList();
        Assert.True(found.Count == 0, $"{found.Count} strings: " + string.Join("; ", found));
    }

    [Fact]
    public void Chinese_quotes_are_one_kind_the_curly_ones()
    {
        var found = Entries().Where(e => e.Zh.IndexOfAny(['「', '」', '『', '』']) >= 0).Select(e => $"{e.Key}: {e.Zh}").ToList();
        Assert.True(found.Count == 0, $"{found.Count} strings: " + string.Join("; ", found));
    }

    [Fact]
    public void No_english_string_puts_a_count_before_a_word_that_takes_its_number()
    {
        // "1 need you", "1 earlier acts", "(1 lines)": a count stands after its label ("Needs you: 1"), after "of", or before a word with no number.
        var agreeing = new Regex(@"(?<!of )\{(count|stops|lines|uses|total)\} (?!(running|open|at work|given)\b)[a-z]+");
        var found = Entries().Where(e => agreeing.IsMatch(e.En)).Select(e => $"{e.Key}: {e.En}").ToList();
        Assert.True(found.Count == 0, $"{found.Count} strings: " + string.Join("; ", found));
    }

    [Fact]
    public void No_window_string_keeps_a_word_the_owner_cannot_read()
    {
        var entries = Entries().ToList();
        // A session is a session; root is you; a role is filled by one who takes it; a request goes to your rules; the agents are named once.
        var retiredEn = new Regex(@"\b(this|the|its|that|whose) line\b|\bline(@|['’]s)|\b(root|holder|holders|cast|casting|harness|judge|reader|host|owner)\b|\bparts?\b|delivery unit|nobody is cast|claude-code|codex-acp", RegexOptions.IgnoreCase);
        var retiredZh = new Regex("这条线|该线|本线|持有者|担当者|人选|所有者|主人|交付单元|主机|裁决者|运行模式|指派|一段|下一段|角色分配");
        // An argument's name is not a word of the sentence ("{line}", "{holder}").
        var found = entries.SelectMany(e => new[] { (e.Key, Word: retiredEn.Match(Regex.Replace(e.En, @"\{\w+\}", " ")).Value), (e.Key, Word: retiredZh.Match(Regex.Replace(e.Zh, @"\{\w+\}", " ")).Value) }).Where(x => x.Word.Length > 0).Select(x => $"{x.Key}: {x.Word}").Distinct().ToList();
        Assert.True(found.Count == 0, string.Join("; ", found));
    }

    [Fact]
    public void A_cause_that_needs_you_says_what_happened_and_the_act_that_answers_it_and_none_in_the_engines_words()
    {
        string[] causes = ["lines.waits.nobody", "lines.waits.stalled", "lines.waits.ended", "lines.waits.stopped", "lines.waits.uncertain", "lines.waits.permission"];
        var act = new Regex(@"\b(Tell it|Say|Stop|Allow|Start it again)\b");
        var engine = new Regex("it needs you|nobody supervises|builder role|see the question|are not sent again", RegexOptions.IgnoreCase);
        var found = Entries().Where(e => causes.Contains(e.Key)).Where(e => !act.IsMatch(e.En) || engine.IsMatch(e.En) || !Regex.IsMatch(e.Zh, "告诉|说|停止|允许|重新启动")).Select(e => $"{e.Key}: {e.En}").ToList();
        Assert.True(found.Count == 0, string.Join("; ", found));
    }
}
