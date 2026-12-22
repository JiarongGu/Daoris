using System.Collections.Immutable;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Grok;

/// <summary>Grok Build as an ACP agent on a sign-in kept under the account's GROK_HOME, or Grok's own default home. A run is one new session,
/// seeded with the plain rendering; Grok's own tools are seen as it runs them and the doors are decided by the runtime.</summary>
public sealed class GrokDriver(TimeProvider clock) : IDriver
{
    readonly Card card = new("grok")
    {
        Models = [new("grok-4.7", 256_000)], AcceptsNamedModels = true, ReportsFullTier = true, Seeding = Seeding.Plain, Family = "Grok",
        LaunchVariables = ["PATH"],
        Catches = new[] { ActClass.Read, ActClass.Write, ActClass.Run, ActClass.Fetch, ActClass.Other }
            .ToImmutableDictionary(c => c, _ => Catch.Seen).Add(ActClass.Door, Catch.Decided),
    };

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.Home, Login.ReadAsync);

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, (required, _) =>
        {
            var launch = Launch.For(start, required);
            return Task.FromResult(new StreamRun.Prepared(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new GrokRun(start, sink, machine, program, clock)));
        }, ct);
}

/// <summary>`grok agent --no-leader stdio`: a process of the run's own, so its environment applies and its stop reaches it. Grok keeps its sign-in under
/// GROK_HOME, its own default where the cast's environment names none.</summary>
public sealed record Launch(string Program, ImmutableArray<string> Arguments, string Folder, ImmutableDictionary<string, string> Environment)
{
    public const string Home = "GROK_HOME";

    public static Launch For(RunStart start, ProgramEnvironment required)
    {
        if (start.Mark != null) throw new MarkRefusedException();
        if (start.ReadOnly || start.Harness == Harness.Restricted) throw new NotSupportedException("grok runs with its own harness only");
        ArgumentException.ThrowIfNullOrWhiteSpace(start.Cast.Model);
        return new("grok", ["agent", "--no-leader", "stdio"], start.Folder, required.Start(start.Env).ToImmutableDictionary(required.Comparer));
    }
}
