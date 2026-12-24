using Daoris.Driver.Acp;

/// <summary>The test assembly's own entry, which the test runner never calls: a program that uses the ACP library, as every host does, for the case that
/// starts the tools' child for real (<see cref="Daoris.Driver.Grok.Tests.RunTests"/>).</summary>
static class Program
{
    static int Main(string[] args) => AcpTools.Enter(args) ?? 2;
}
