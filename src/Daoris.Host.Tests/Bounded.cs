namespace Daoris.Host.Tests;
static class Bounded { public static CancellationToken Token => new CancellationTokenSource(TimeSpan.FromSeconds(90)).Token; }   // ends a wait the test would hold for ever: its failure is a hang's, not an assertion's
