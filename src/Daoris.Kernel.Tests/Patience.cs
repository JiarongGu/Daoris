namespace Daoris.Kernel.Tests;

/// <summary>The one hang guard of the tests' waits, on the wall clock. A test waits on the event it expects (a fact written, a signal, a process's exit) and moves
/// its <see cref="FakeClock"/> for whatever is timed; this only ends a wait whose event would never come, so it is long enough that a loaded machine never reaches
/// it on a wait that would end. One file, linked into each test project that waits on another thread or process.</summary>
static class Patience
{
    public static readonly TimeSpan Span = TimeSpan.FromMinutes(5);

    /// <summary>A token that ends at the guard.</summary>
    public static CancellationToken Token => new CancellationTokenSource(Span).Token;
}
