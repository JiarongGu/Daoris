using Xunit;

namespace Daoris.Hal.Tests;

/// <summary>The names whole writes give their temps, which a watch drops.</summary>
public sealed class TempNamesTests
{
    [Theory]
    [InlineData(".a.txt.0123456789abcdef0123456789abcdef.tmp", true)]
    [InlineData("..0123456789abcdef0123456789abcdef.tmp", false)]          // no file's name
    [InlineData(".a.txt.0123456789ABCDEF0123456789ABCDEF.tmp", false)]    // the rule writes lower case
    [InlineData(".a.txt.0123456789abcdef0123456789abcde.tmp", false)]     // one digit short
    [InlineData("a.txt.0123456789abcdef0123456789abcdef.tmp", false)]     // no leading dot
    [InlineData(".a.txt.old.tmp", false)]                                  // someone's own
    [InlineData("a.txt", false)]
    public void A_name_is_a_whole_write_s_temp_only_as_the_rule_makes_one(string name, bool temp) => Assert.Equal(temp, TempNames.IsTemp(name));

    [Fact]
    public void Every_temp_the_rule_makes_is_a_temp() => Assert.True(TempNames.IsTemp(TempNames.For("report.md")));
}
