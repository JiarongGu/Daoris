using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

/// <summary>How much a model holds on the account it runs on (note 192): what was measured there, else what its maker listed there, else the card. Nothing
/// passes from one account to the next, and nobody's word is no word.</summary>
public sealed class ModelWindowTests
{
    const string Me = "me", You = "you";
    static readonly Policy Rules = new(Rig.Ending);

    // The scripted driver's program answers each check with the next of these.
    readonly Queue<AccountReport> reports = [];
    readonly Scripted driver;

    public ModelWindowTests() => driver = new(Rig.Provider, new TaskCompletionSource().Task, handsBack: false, model: "asked")
    {
        Accounts = new("WORK_HOME", (_, _, _, _) => Task.FromResult(reports.Dequeue())),
    };

    static AccountReport Signed(string identity, int? window) => new(AccountPhase.SignedIn, identity) { Catalog = [new("asked", window)] };

    async Task Read(Rig rig, string account, string identity, int? window)
    {
        reports.Enqueue(Signed(identity, window));
        await rig.ReadAccount(account);
    }

    static JsonNode Opening(Rig rig, string id) => Rig.Body(rig.Record().Last(Rig.Written(RunOpened, id)));

    static async Task<(int?, string?)> Window(Rig rig, string id)
    {
        var view = Rig.Body((await rig.Call(Context, id)).Reply!);
        return (view["window"]?.GetValue<int>(), view["windowSource"]?.GetValue<string>());
    }

    [Fact]
    public async Task A_run_opens_with_what_its_account_was_listed_and_goes_on_with_what_was_measured_even_after_a_restart()
    {
        await using var rig = await Rig.Open(WaitFixture.Accounts, Rules, driver);
        await Read(rig, "day", Me, 50_000);
        var id = await rig.Running(cast: new(Rig.Provider, "asked", Account: "day"));

        var opened = Opening(rig, id);
        Assert.Equal((50_000, 50_000 - Rules.Reserve), (opened["whole"]!.GetValue<int>(), opened["limit"]!.GetValue<int>()));
        Assert.Equal((50_000, "listed"), await Window(rig, id));
        var ran = Rig.Body((await rig.Call(Context, id)).Reply!)["ran"]!;
        Assert.Equal(("asked", "high"), (ran["model"]!.GetValue<string>(), ran["effort"]!.GetValue<string>()));

        driver.Current.Fill(100, 40_000);
        await rig.Yield(id, driver.Current, "done");
        Assert.Equal((40_000, "measured"), await Window(rig, id));

        // Nobody has read the account again by now, so its fingerprint is of the home alone.
        await using var again = await rig.Restart(quit: true);
        Assert.Equal((40_000, "measured"), await Window(again, id));
        await again.SayAndRun(id, "more", 2);
        Assert.Equal(40_000, Opening(again, id)["whole"]!.GetValue<int>());

        // The home has another login now, and what the one before could hold is not said of it.
        await Read(again, "day", You, 9_000);
        Assert.Equal((9_000, "listed"), await Window(again, id));
    }

    [Fact]
    public async Task Work_that_moves_to_another_account_takes_no_window_along()
    {
        await using var rig = await Rig.Open(WaitFixture.Accounts, Rules, driver);
        await Read(rig, "day", Me, 50_000);
        await Read(rig, "spare", You, 9_000);
        var id = await rig.Running(cast: new(Rig.Provider, "asked"));
        Assert.Equal("day", Opening(rig, id)["cast"]!["account"]!.GetValue<string>());
        driver.Current.Fill(100, 40_000);

        WaitFixture.Limit(driver, rig.Clock.Now.AddHours(1));
        await rig.Ran(id, 2);

        var opened = Opening(rig, id);
        Assert.Equal(("spare", 9_000), (opened["cast"]!["account"]!.GetValue<string>(), opened["whole"]!.GetValue<int>()));
        Assert.Equal((9_000, "listed"), await Window(rig, id));
    }

    // The brief is pinned, so nothing can shorten it, and 20,000 tokens fit neither of the smaller windows.
    [Theory]
    [InlineData(64_000, "third", "spare")]
    [InlineData(8_000, "night", null)]
    [InlineData(null, "third", "spare")]
    public void An_account_whose_model_is_too_small_is_passed_over_for_one_with_room(int? third, string expected, string? without)
    {
        var empty = ImmutableSortedDictionary<string, string>.Empty;
        Cast current = new("scripted", "named", Account: "day");
        var given = new Given(1, Harness.Full, ImmutableSortedDictionary<string, Door>.Empty, empty, current, empty, "", "") { Next = [new("second", "named")] };
        var s = new Session("s") { Entries = [new(1, Entry.Brief, "build", Tokens: 20_000)], Delivered = [1] };
        int? Holds(string? account) => account switch { "spare" => 8_000, "third" => third, _ => 64_000 };
        AccountModels Models(Cast cast, string? id) => new(id, [new("named", cast.Account is null ? null : Holds(cast.Account))]);
        var plan = MovePlan.Choose(s, current, DateTimeOffset.MaxValue, [LimitStep.Account, LimitStep.Agent], given, DateTimeOffset.UnixEpoch, 4096,
            cast => new Scripted(cast.Provider!).Describe() with { Models = [], AcceptsNamedModels = true }, [], [], models: Models);
        var asked = 0;
        while (plan is MovePlan.Candidate candidate)
        {
            plan = candidate.Check(new Dictionary<(string, string?), AccountUsage>());
            while (plan is MovePlan.Explain check)
            {
                Assert.True(++asked < 10, "it goes round");
                var free = (check.Cast.Provider == "second" ? ["night"] : new[] { "spare", "third" }).Except(check.Except).FirstOrDefault();
                plan = check.Answer(given with { Cast = check.Cast with { Account = free }, AccountId = free, Refusal = free is null ? "no account ready" : null }, null);
            }
        }
        var move = Assert.IsType<MovePlan.Decision>(plan).Move!;
        Assert.Equal((expected, without), (move.To.Account, move.Except.FirstOrDefault()));
    }

    [Fact]
    public async Task A_cast_that_leaves_its_account_open_holds_what_the_roomiest_says_and_is_unknown_while_one_of_them_is()
    {
        var drivers = new Dictionary<string, (IDriver, Card)>
        {
            [Rig.Provider] = (driver, driver.Describe() with { Models = [], AcceptsNamedModels = true }),
        };
        TaskCompletionSource read = new();
        await using var accounts = new ProviderAccounts(drivers, new NoPrograms(), new FakeClock(), all =>
        {
            if (all.SelectMany(p => p.Accounts).All(a => a.Operation is null)) read.TrySetResult();
        }, CancellationToken.None);
        accounts.Configure(new([SettingsFile.Read(new(), $$"""{"version":1,"accounts":{{Rig.Accounts}}}""", Scope.Machine)], StringComparer.Ordinal));
        async Task Check(string account, AccountReport report)
        {
            reports.Enqueue(report);
            read = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Assert.True(accounts.Book.Press("refresh", $"{account}-{reports.GetHashCode()}-{report.Identity}", Rig.Provider, account, null));
            await read.Task.WaitAsync(Patience.Token);
        }
        Cast open = new(Rig.Provider, "asked"), day = open with { Account = "day" };
        int? Holds(Cast cast, string? id = null) => new WindowReadings().SizeFor(cast, drivers[Rig.Provider].Item2, 0, accounts.Models(new(), "builder", cast, id)).Whole;

        var before = accounts.Models(new(), "builder", day)!.Id;
        await Check("day", Signed(Me, 50_000));
        Assert.Equal((50_000, null), (Holds(day), Holds(open)));
        await Check("spare", Signed(You, 90_000));
        Assert.Equal((50_000, 90_000), (Holds(day), Holds(open)));

        // An attempt prepared before anyone had looked is of whoever that was. One prepared for somebody else is not told of this one's models.
        var mine = accounts.Models(new(), "builder", day)!.Id;
        Assert.Equal(50_000, Holds(day, before));
        await Check("day", Signed(You, 9_000));
        Assert.Equal((9_000, null), (Holds(day), Holds(day, mine)));
        Assert.Null(accounts.Models(new(), "builder", new("absent", "asked")));
    }

    /// <summary>The driver here answers without a program.</summary>
    sealed class NoPrograms : IAccountHost
    {
        public StringComparer VariableNames => StringComparer.Ordinal;
        public string Folder => "/home";
        public Task<ProgramEnvironment> EnvironmentAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<T> RunAsync<T>(AccountStart start, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
