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
