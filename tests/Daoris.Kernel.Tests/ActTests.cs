using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>The act as data (D412): what it holds is its own, so an act held while its card stands is judged as it was asked, whatever its caller does to the lists it passed.</summary>
public class ActTests
{
    [Fact]
    public void An_act_keeps_its_command_and_paths_as_given_when_the_caller_changes_its_lists_after()
    {
        List<string> argv = ["cat", "a.txt"], paths = ["a.cs"];
        List<IReadOnlyList<string>> parts = [argv];
        var run = Act.Running("builder", "machine", "a", parts, cwd: "/copy", root: "/copy");
        var land = Act.Of(Act.Land, "machine", "a", "builder", paths);
        argv[1] = "/etc/hosts";   // a word of a part
        parts.Add(["rm", "-rf", "x"]);   // a part
        paths.Add("daoris.json");
        Assert.Equal(("cat a.txt", "a.cs"), (string.Join(" ; ", run.Command!.Parts.Select(p => string.Join(' ', p))), string.Join(" ; ", land.Paths!)));
    }
}
