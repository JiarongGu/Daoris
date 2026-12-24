using System.Collections.Immutable;
using Daoris.Configuration;
using Daoris.Driver.Acp;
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
        // As Grok Build 1.0.112 lists it. What an account reports goes before this.
        Models = [new("grok-4.7", 256_000) { DisplayName = "Grok 4.7", Efforts = ["xhigh", "high", "medium", "low"], DefaultEffort = "high" }],
        AcceptsNamedModels = true, Seeding = Seeding.Plain, Family = "Grok",
        // Own names no class: Grok asks only where its own settings have it ask, so this launch can hold none. What it does ask is still decided.
        LaunchVariables = ["PATH"],
    };

    public Card Describe() => card;
    public AccountAccess Accounts { get; } = new(Launch.Home, Login.ReadAsync) { SiteHome = "~/.grok" };

    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
        StreamRun.StartAsync(machine, clock, async (required, token) =>
        {
            var setup = await Carried.ReadAsync(new(machine, required, start, token), required.Start(start.Env),
                required.Names == StringComparison.OrdinalIgnoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).ConfigureAwait(false);
            var launch = Launch.For(start, required, setup);
            return new(launch.Program, launch.Arguments, launch.Folder, launch.Environment,
                program => new AcpRun(start, new GrokDialect(), sink, machine, required, program, clock) { Setup = setup.Session });
        }, ct);
}

/// <summary>`grok agent --no-leader stdio`: a process of the run's own, so its environment applies and its stop reaches it. Grok keeps its sign-in under
/// GROK_HOME, its own default where the cast's environment names none.</summary>
public sealed record Launch(string Program, ImmutableArray<string> Arguments, string Folder, ImmutableDictionary<string, string> Environment)
{
    public const string Home = "GROK_HOME";

    public static Launch For(RunStart start, ProgramEnvironment required, Carried? setup = null)
    {
        if (start.Mark != null) throw new MarkRefusedException();
        if (start.ReadOnly || !OwnRules.Classes.All(start.Allows)) throw new NotSupportedException("grok runs with all of its own tools only");
        ArgumentException.ThrowIfNullOrWhiteSpace(start.Cast.Model);
        setup ??= Carried.Nothing;
        return new("grok", ["agent", "--no-leader", .. setup.Folders.SelectMany(folder => new[] { "--plugin-dir", folder }), "stdio"], start.Folder,
            required.Start(start.Env, setup.Switches).ToImmutableDictionary(required.Comparer));
    }
}
