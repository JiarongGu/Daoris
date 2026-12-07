namespace Daoris.Kernel.Tests;

/// <summary>The one hang guard of the tests' waits, on the wall clock. A test waits on the event it expects (a fact written, a signal, a process's exit) and moves
/// its <see cref="FakeClock"/> for whatever is timed; this only ends a wait whose event would never come, saying what it waited for. Two minutes: a wait that would end
/// does so well inside it on a loaded run (the slowest case measured under load, a few git starts with the cores held by other builds, took 133 s whole, and one wait
/// is a part of a case). It stays under the hang limit of the projects that link it (five minutes, Directory.Build.props), so the guard's words come before VSTest
/// ends the host. One file, linked into each test project that waits on another thread or process.</summary>
static class Patience
{
    public static readonly TimeSpan Span = TimeSpan.FromMinutes(2);

    /// <summary>A token that ends at the guard.</summary>
    public static CancellationToken Token => new CancellationTokenSource(Span).Token;
}
