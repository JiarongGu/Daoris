using System.Text.Json;
using Daoris.Hal;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>What a text of an earlier home says once that home is in another folder (note 227).</summary>
public sealed class RelocationTests
{
    static readonly Relocation Moved = new([FilePath.Parse("D:/Old/活动 home")], FilePath.Parse("E:/新 home"), foldsCase: true, beside: ["活动 home - Copy"],
        names: new Dictionary<string, string> { ["0123456789abcdef0123456789abcdef"] = "fedcba9876543210fedcba9876543210" },
        branches: new Dictionary<string, string> { ["daoris/12"] = "daoris/12.2" });

    [Theory]
    [InlineData("D:/Old/活动 home", "E:/新 home")]
    [InlineData("see D:/Old/活动 home/copies/a.cs:12, please", "see E:/新 home/copies/a.cs:12, please")]
    [InlineData(@"cd ""d:\old\活动 home\copies""", @"cd ""E:\新 home\copies""")]
    [InlineData("/d/Old/活动 home/x and /mnt/d/Old/活动 home/x", "/e/新 home/x and /mnt/e/新 home/x")]
    [InlineData("file:///D:/Old/%E6%B4%BB%E5%8A%A8%20home/x", "file:///E:/%E6%96%B0%20home/x")]
    [InlineData("copies/0123456789abcdef0123456789abcdef on daoris/12.", "copies/fedcba9876543210fedcba9876543210 on daoris/12.2.")]
    [InlineData("refs/heads/daoris/12", "refs/heads/daoris/12.2")]
    // A language without spaces runs on into a path or a branch, and on from it.
    [InlineData("在D:/Old/活动 home/copies/编号/a.cs", "在E:/新 home/copies/编号/a.cs")]
    [InlineData("看D:/Old/活动 home里的草稿", "看E:/新 home里的草稿")]
    [InlineData("在/d/Old/活动 home/x，路径：/d/Old/活动 home", "在/e/新 home/x，路径：/e/新 home")]
    [InlineData("在daoris/12上，再看 HEAD:daoris/12 和 main..daoris/12", "在daoris/12.2上，再看 HEAD:daoris/12.2 和 main..daoris/12.2")]
    [InlineData("在D:/Old/活动 home/copies/0123456789abcdef0123456789abcdef/a.cs", "在E:/新 home/copies/fedcba9876543210fedcba9876543210/a.cs")]
    // The same words within another path are that path's, and an id in a copy somebody keeps elsewhere is still the folder's name there.
    [InlineData("D:/Old/活动 home里/x", null)]
    [InlineData("D:/项目/d/Old/活动 home/x", null)]
    [InlineData("D:/work/daoris/12 and D:/项目/活动daoris/12 and origin/daoris/12", null)]
    [InlineData("在E:/backup/copies/0123456789abcdef0123456789abcdef/a.cs", null)]
    // Beside it, or with a longer name, is somebody else's. A saved commit stays under the name the repository has it by.
    [InlineData("D:/Old/活动 home2/x", null)]
    [InlineData("D:/Old/活动 home - Copy/x", null)]
    [InlineData("D:/Old/活动 home.bak", null)]
    [InlineData("xD:/Old/活动 home", null)]
    [InlineData("daoris/123, daoris/12.3 and daoris/12/x", null)]
    [InlineData("refs/daoris/saves/0123456789abcdef0123456789abcdef/1", null)]
    public void A_text_names_the_new_places_in_its_own_spelling_and_leaves_the_rest(string text, string? becomes)
    {
        becomes ??= text;
        Assert.Equal(becomes, Moved.Text(text));
        // The record holds JSON, and JSON within JSON. An encoder writes the same words in more than one way.
        var once = JsonSerializer.Serialize(new { said = "first\n" + text });
        Assert.Equal("first\n" + becomes, Said(Moved.Text(once)));
        Assert.Equal("first\n" + becomes, Said(Said(Moved.Text(JsonSerializer.Serialize(new { said = once })))));
    }

    [Fact]
    public void What_the_person_said_of_the_earlier_home_stays_said_of_it_wherever_it_is_quoted()
    {
        const string clear = "清理D:/Old/活动 home/drafts里的草稿";
        Assert.All((string[])[clear, "Clear out D:/Old/活动 home/drafts", "D:/Old/活动 home 可以删了"], line => Assert.True(Moved.Speaks(line)));
        // A place alone is the thing itself, and somebody else's folder says nothing of this one.
        Assert.All((string[])["D:/Old/活动 home/drafts", "\"D:/Old/活动 home/a.cs\"", "copies/0123456789abcdef0123456789abcdef", "clear out D:/Old/other"], line => Assert.False(Moved.Speaks(line)));

        var kept = new Relocation([FilePath.Parse("D:/Old/活动 home")], FilePath.Parse("E:/新 home"), foldsCase: true, beside: [], names: new Dictionary<string, string>(),
            branches: new Dictionary<string, string>(), words: [clear]);
        var brief = $"You work in D:/Old/活动 home/x.\n> {clear}\nThen look at D:/Old/活动 home/y.";
        var becomes = $"You work in E:/新 home/x.\n> {clear}\nThen look at E:/新 home/y.";
        Assert.Equal(becomes, kept.Text(brief));
        var once = JsonSerializer.Serialize(new { said = brief });
        Assert.Equal(becomes, Said(kept.Text(once)));
        Assert.Equal(becomes, Said(Said(kept.Text(JsonSerializer.Serialize(new { said = once })))));
    }

    static string Said(string json) => JsonElement.Parse(json).GetProperty("said").GetString()!;

    [Fact]
    public void A_home_on_a_share_is_named_whole_too()
    {
        var away = new Relocation([FilePath.Parse("D:/old")], FilePath.Parse("//server/share/new"), foldsCase: true, beside: [], names: new Dictionary<string, string>(), branches: new Dictionary<string, string>());
        Assert.Equal(@"\\server\share\new\x", away.Text(@"D:\old\x"));
        Assert.Equal("//server/share/new/x", away.Text("D:/old/x"));
        var back = new Relocation([FilePath.Parse("//server/share/new")], FilePath.Parse("D:/old"), foldsCase: true, beside: [], names: new Dictionary<string, string>(), branches: new Dictionary<string, string>());
        Assert.Equal(@"D:\old\x", back.Text(@"\\server\share\new\x"));
        Assert.Equal(@"D:\old\x", Said(back.Text(JsonSerializer.Serialize(new { said = @"\\server\share\new\x" }))));
    }
}
