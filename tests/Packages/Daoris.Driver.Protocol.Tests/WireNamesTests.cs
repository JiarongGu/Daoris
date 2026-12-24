using Xunit;

namespace Daoris.Driver.Tests;

public sealed class WireNamesTests
{
    static string[] Names(params string[] doors)
    {
        var names = WireNames.Of(doors);
        Assert.Equal(doors.Order(StringComparer.Ordinal), names.Values.Order(StringComparer.Ordinal));
        Assert.All(names.Keys, name => Assert.Matches("^[A-Za-z0-9_-]{1,64}$", name));
        return [.. doors.Select(door => names.Single(pair => pair.Value == door).Key)];
    }

    [Fact]
    public void A_legal_name_stays_as_written_and_another_stays_readable() =>
        Assert.Equal(["hand_back", "plugin_tidy_search", "own___"], Names("hand_back", "plugin.tidy.search", "own.构建"));

    [Fact]
    public void Two_doors_never_share_a_name_and_the_legal_one_keeps_it() =>
        Assert.Equal(["a_b_3", "a_b_4", "a_b", "a_b_2"], Names("a b", "a.b", "a_b", "a_b_2"));

    [Fact]
    public void Long_names_are_cut_and_still_differ()
    {
        var names = Names("plugin." + new string('x', 90) + ".one", "plugin." + new string('x', 90) + ".two");
        Assert.All(names, name => Assert.Equal(64, name.Length));
        Assert.NotEqual(names[0], names[1]);
    }
}
