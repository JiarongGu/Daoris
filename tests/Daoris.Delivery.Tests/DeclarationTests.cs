using Xunit;

namespace Daoris.Delivery.Tests;

public sealed class DeclarationTests
{
    [Theory]
    [InlineData("""{"gates":[]}""", "daoris apply")]
    [InlineData("""{"delivery":{"readers":[]}}""", "daoris apply")]
    [InlineData("""{"checks":[null]}""", "empty")]
    [InlineData("""{"checks":[{"name":"x","role":"reader","run":"fast"}]}""", "exactly one")]
    [InlineData("""{"checks":[{"name":"x"}]}""", "exactly one")]
    [InlineData("""{"checks":[{"name":"x","run":"fast"},{"name":"x","role":"review"}]}""", "twice")]
    [InlineData("""{"checks":[{"name":"x","run":"fast","minutes":0}]}""", "minutes")]
    [InlineData("""{"checks":[{"name":"x","run":"bad \"quote"}]}""", "quote")]
    [InlineData("""{"delivery":{"tries":0}}""", "tries")]
    public void Refuse_an_ambiguous_or_unusable_requirement(string json, string why) =>
        Assert.Contains(why, Assert.Throws<DeclarationRefused>(() => Declaration.Parse(json)).Message);

    [Fact]
    public void Only_programs_are_due_and_an_absent_declaration_owes_none()
    {
        Assert.Empty(Declaration.Parse(null).Checks);
        var rules = Declaration.Parse("""
            {"checks":[{"name":"reader","role":"review"},{"name":"verify","run":"tool \"two words\" \"\""}]}
            """);
        var check = Assert.Single(rules.Checks);
        Assert.Equal(["tool", "two words", ""], check.Arguments());
        Assert.Equal(15, check.Minutes);
    }
}
