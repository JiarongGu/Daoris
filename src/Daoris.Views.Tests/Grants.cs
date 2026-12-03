using Daoris.Access;
using Daoris.Kernel;

namespace Daoris.Views.Tests;

/// <summary>The gate the service asks whether a caller may press (D397): a real one over a folder of its own under `_fixtures/`.</summary>
static class Grants
{
    public static Gate Gate()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return new Gate(Path.Combine(root, "_fixtures", "views-grants", Guid.NewGuid().ToString("N")[..8]), new SystemClock());
    }
}
