using Daoris.Testing;

namespace Daoris.Hal.Windows.Tests;

/// <summary>The system's seal (this user's DPAPI), held to the seal contract.</summary>
public sealed class SystemSealTests : SealChecks
{
    protected override ISeal Open() => new SystemSeal();
}
