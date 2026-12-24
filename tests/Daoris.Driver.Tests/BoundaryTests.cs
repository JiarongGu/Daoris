using System.Reflection;
using Daoris.Extension;
using Xunit;

namespace Daoris.Driver.Tests;

/// <summary>What comes along with a package. A library that enters here enters the output of every driver and extension built outside this tree.</summary>
public sealed class BoundaryTests
{
    [Fact]
    public void A_driver_brings_the_contracts_and_neither_the_kernel_nor_the_runtime() =>
        Assert.Equal(["Daoris.Driver", "Daoris.Driver.Protocol", "Daoris.Hal.Calls", "Daoris.Runtime.Protocol"], Brought(typeof(StreamRun)));

    [Fact]
    public void Joining_the_start_brings_nothing_else() => Assert.Equal(["Daoris.Extension"], Brought(typeof(IExtension)));

    static IEnumerable<string> Brought(Type of)
    {
        var framework = Path.GetDirectoryName(typeof(object).Assembly.Location);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        Follow(of.Assembly);
        return found;

        void Follow(Assembly assembly)
        {
            if (Path.GetDirectoryName(assembly.Location) == framework || !found.Add(assembly.GetName().Name!)) return;
            foreach (var next in assembly.GetReferencedAssemblies()) Follow(Assembly.Load(next));
        }
    }
}
