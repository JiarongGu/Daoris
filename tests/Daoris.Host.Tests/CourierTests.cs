using System.Text;
using Daoris.Hal;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>A conversation's files go to a companion of another project and what they made of them comes back (note 180), over the whole host and a restart.
/// There is no repository anywhere. The agents are scripted, so this proves what each was handed, not what a model makes of it.</summary>
public sealed class CourierTests : WorkFixture
{
    const string Settings = """
        { "version": 1,
          "companions": { "c-2": { "name": "石榴", "instructions": "先给结论。" } },
          "defaults": { "cast": { "provider": "alpha" } },
          "roles": { "writer": { "delegates": [ { "role": "guest", "workspace": "reed" } ] }, "guest": { "cast": { "provider": "beta" } } } }
        """;
    const string Sheet = "场地表.xlsx", Names = "名单.csv";
    static readonly string People = string.Concat(Enumerable.Range(1, 3000).Select(n => $"海棠{n},{n % 7}\n"));

    static object Kept(KeptFile file) => new { name = file.Name, text = "", file };
    static byte[] Book(byte version) => [0x50, 0x4B, 3, 4, version, .. Enumerable.Range(0, 200).Select(n => (byte)(n * 11))];

    [Fact]
    public async Task The_files_named_go_to_a_companion_elsewhere_in_the_very_version_and_what_they_made_comes_back_also_after_a_restart()
    {
        var window = await TwoMakers(machine: Settings, handsBack: false, readerHandsBack: false);
        var (first, second, third) = (await Give(window, Sheet, Book(1)), await Give(window, Sheet, Book(2)), await Give(window, Sheet, Book(3)));
        var other = await Give(window, "合同.pdf", "%PDF"u8.ToArray());
        var talk = await Press(window, "home", "start", new { workspace = "lake", role = "writer", text = "周末的活动，材料都在这里。",
            materials = new[] { Kept(first), Kept(other), new { name = Names, text = People } } });
        var row = "session/" + talk.Session;
        await Until(window, () => alpha.Turns.Count == 1);

        async Task Say(string text, object question, params object[] materials)
        {
            await Observe(window, rows => rows.SingleOrDefault(r => r.Id == row && r.Acts.Contains("send") && !r.Acts.Contains("interrupt")));
            alpha.Tools = [("ask", question)];
            var said = await Press(window, row, "send", new { text, materials });
            Assert.True(said.Refusal is null, said.Refusal?.Text);
        }

        async Task<(string Told, string Came)> Asks(string text, object question, string answer, (string Name, string Text)? made, params object[] materials)
        {
            var hold = new TaskCompletionSource();
            (beta.BeforeTurn, beta.Saying) = (hold.Task, (_, _) => "看完了。");
            var (asked, turns) = (beta.Turns.Count, alpha.Turns.Count);
            await Say(text, question, materials);
            await Until(window, () => beta.Turns.Count > asked || alpha.Refusal is not null);
            Assert.True(beta.Turns.Count > asked, alpha.Refusal);
            alpha.Tools = [];
            if (made is { } file) await files.WriteWholeAsync(FilePath.Parse(beta.Starts.Last().Folder) / file.Name, Encoding.UTF8.GetBytes(file.Text));
            beta.Tools = [(Session.HandBack, new { result = answer, files = made is null ? Array.Empty<string>() : [made.Value.Name] })];
            var told = beta.Turns.Last().Input.Text;
            hold.SetResult();
            await Until(window, () => alpha.Turns.Count == turns + 2);
            Assert.Null(beta.Refusal);
            return (told, alpha.Turns.Last().Input.Text);
        }

        // The person's second version arrives with the words that lead to the question. The agent names the old one too, and the list that was given as words.
        const string Checked = "日期,人数\n周六,5\n";
        var (told, came) = await Asks("场地表换了，请对岸的石榴核一下。", new
        {
            role = "guest", companion = "c-2", text = "两版场地表差在哪？名单坐得下吗？", materials = new[] { Sheet + ", version 1", Sheet, Names },
        }, "新版多一间，坐得下。", ("核对.csv", Checked), Kept(second));
        Assert.StartsWith("两版场地表差在哪？名单坐得下吗？", told);
        Assert.Equal(Book(1), Held(beta, Scripted.ListedFile(told, Sheet, "version 1, from person")));
        Assert.Equal(Book(2), Held(beta, Scripted.ListedFile(told, Sheet, "version 2, from person")));
        Assert.Equal(People, Encoding.UTF8.GetString(Held(beta, Scripted.ListedFile(told, Names, "version 1, from person"))!));
        Assert.DoesNotContain("合同.pdf", told);
        // The words are in the file, and whoever asked heard which versions went and whose they are.
        Assert.DoesNotContain("海棠", told);
        Assert.InRange(told.Length, 1, 1000);
        Assert.Contains($"{Sheet}, version 1, from person; {Sheet}, version 2, from person; {Names}, version 1, from person. ", alpha.Results.Last());

        Assert.Contains("新版多一间，坐得下。", came);
        var back = came.Split('\n').Single(l => l.StartsWith("[file 核对.csv] ", StringComparison.Ordinal))["[file 核对.csv] ".Length..];
        Assert.Equal(Checked, Encoding.UTF8.GetString(Held(alpha, back)!));

        await Quit();
        // Whoever goes on after a restart has the files in their folder again, and the one asked on has those of the first question beside the new one.
        await files.WriteWholeAsync(FilePath.Parse(alpha.Starts.Last().Folder) / first.Place, "changed"u8.ToArray());
        window = await Open();
        var id = System.Text.RegularExpressions.Regex.Match(came, "ask session \"([0-9]+)\"").Groups[1].Value;
        var (more, _) = await Asks("又换了一版。", new { session = id, text = "这一版呢？接着你的表核。", materials = new[] { Sheet, "核对.csv" } }, "也行。", null, Kept(third));
        Assert.Contains("这一版呢？", more);
        Assert.Equal(Book(3), Held(beta, Scripted.ListedFile(more, Sheet, "version 3, from person")));
        Assert.Equal(Checked, Encoding.UTF8.GetString(Held(beta, Scripted.ListedFile(more, "核对.csv", "version 1"))!));
        Assert.Equal(Book(1), Held(beta, first.Place));
        Assert.Contains(beta.Starts.Last().Window, e => e.Text.Contains(second.Place, StringComparison.Ordinal));
    }
}
