using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Runtime.Tests;

public sealed class MaterialVersionTests
{
    [Fact]
    public void Passing_on_an_earlier_version_again_does_not_invent_a_third_revision()
    {
        const string name = "table.pdf";
        NamedFile first = new(name, 1, "") { File = new(name, "attachments/a/table.pdf", 7) };
        NamedFile last = new(name, 2, "") { File = new(name, "attachments/b/table.pdf", 8) };
        static Entry Question(int n, NamedFile f) => new(n, Entry.Question, "Check." + f.Written()) { Files = [f.File!] };
        var reader = new Session("reader") { Entries = [Question(1, last), Question(2, first), Question(3, last)] };
        var next = Handing.For(reader, [first, last, first]);
        Assert.Equal([1, 2], next.Select(f => f.Revision));
        var changed = first with { File = new(name, "attachments/c/table.pdf", 8) };
        var more = Handing.For(reader, [changed, last]);
        Assert.Equal([3, 2], more.Select(f => f.Revision));
    }
}
