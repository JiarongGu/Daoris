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
    [InlineData("""{"checks":[{"name":"x","run":"npm test && npm run lint"}]}""", "x cannot run as written. `&&`")]
    [InlineData("""{"checks":[{"name":"x","run":"node a.mjs; node b.mjs"}]}""", "powershell -NoProfile -Command \"node a.mjs; node b.mjs\"")]
    [InlineData("""{"delivery":{"land":"ship | tee log"}}""", "delivery.land cannot run as written. `|`")]
    [InlineData("""{"delivery":{"tries":0}}""", "tries")]
    [InlineData("""{"delivery":{"land":" "}}""", "land")]
    [InlineData("""{"delivery":{"generated":["!bad"]}}""", "generated")]
    [InlineData("""{"delivery":{"records":{"TASKS.md":""}}}""", "records")]
    [InlineData("""{"checks":[{"name":"x","run":"fast","readings":["wide"]}]}""", "readings")]
    [InlineData("""{"checks":[{"name":"x","role":"review","readings":[]}]}""", "readings")]
    [InlineData("""{"checks":[{"name":"x","role":"review","readings":["wide","wide"]}]}""", "readings")]
    [InlineData("""{"checks":[{"name":"x","role":"review","readings":[" "]}]}""", "readings")]
    public void Refuse_an_ambiguous_or_unusable_requirement(string json, string why) =>
        Assert.Contains(why, Assert.Throws<DeclarationRefused>(() => Declaration.Parse(json)).Message);

    [Fact]
    public void Each_scope_is_due_and_an_absent_declaration_owes_none()
    {
        Assert.Empty(Declaration.Parse(null).Checks);
        var rules = Declaration.Parse("""
            {"checks":[{"name":"reader","role":"review"},{"name":"verify","run":"tool \"two words\" \"\""},
                       {"name":"design","role":"lead","readings":["wide","close"]}]}
            """);
        Assert.Equal(["reader", "verify", "design", "design"], rules.Checks.Select(c => c.Name));
        var check = rules.Checks[1];
        Assert.Equal(["tool", "two words", ""], check.Arguments());
        // A symbol that parts no two commands, and a path with its quotes inside, are the arguments they look like.
        Assert.Equal(["find", ".", "-exec", "grep", "x", "{}", ";"], new Check("x", "find . -exec grep x {} ;", 1).Arguments());
        Assert.Equal([@"C:\Program Files\x\tool.exe", "a"], new Check("x", @"C:\""Program Files""\x\tool.exe a", 1).Arguments());
        Assert.Equal(15, check.Minutes);
    }
}
