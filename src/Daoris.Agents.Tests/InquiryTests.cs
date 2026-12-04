using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

[Trait("Category", "Process")]
public class InquiryTests : IDisposable
{
    readonly Harness h = new();

    public void Dispose() => h.Dispose();

    Inquiry Ask(string prompt, TimeSpan? deadline = null) => new(TestAgents.Stub, null, h.Dir.Path, prompt, deadline ?? Harness.Guard);

    string ModeOf(string account) => File.ReadAllText(Path.Combine(h.Home(account), "mode"));

    [Fact]
    public async Task A_clean_end_passes_with_the_last_message_said_as_it_was_and_the_tier_that_ran()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var answer = await Inquiries.AskAsync(h.Fleet, Ask("stub:twice narrating first|  the last words, as said "), CancellationToken.None);
        Assert.Equal(Outcome.Pass, answer.Outcome);
        Assert.Equal("the last words, as said", answer.LastMessage.Trim());   // never interpreted: only the last message, its words kept
        Assert.Equal("stub-small", answer.Tier);
    }

    [Fact]
    public async Task A_verdict_looking_word_is_not_read_by_the_mechanism()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var answer = await Inquiries.AskAsync(h.Fleet, Ask("stub:say RED but the mechanism does not read it"), CancellationToken.None);
        Assert.Equal((Outcome.Pass, "RED but the mechanism does not read it"), (answer.Outcome, answer.LastMessage));
    }

    [Fact]
    public async Task A_run_still_going_at_the_deadline_is_timed_out_and_ended_before_the_answer_returns()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var answer = await Inquiries.AskAsync(h.Fleet, Ask("stub:wait", TimeSpan.FromMilliseconds(500)), CancellationToken.None);
        // The stub never ends, so whatever it managed by the deadline (started or not, said "waiting" or not) the run is timed
        // out and its process gone. What it had said by then depends on how loaded the machine is, so it is not asserted.
        Assert.Equal(Outcome.TimedOut, answer.Outcome);
        Assert.Empty(Directory.GetFiles(h.Dir.Sub("records")));   // its process is gone
    }

    [Theory]
    [InlineData("stub:limit")]
    [InlineData("stub:signout")]
    [InlineData("stub:refuse")]
    public async Task A_limit_a_sign_out_or_a_refusal_is_refused_with_the_agents_words(string cue)
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var answer = await Inquiries.AskAsync(h.Fleet, Ask(cue), CancellationToken.None);
        Assert.Equal(Outcome.Refused, answer.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(answer.Raw));
    }

    [Fact]
    public async Task An_agent_with_no_read_only_mode_is_refused_naming_it()
    {
        var answer = await Inquiries.AskAsync(h.Fleet, Ask("x") with { Agent = AgentId.OpenAiCompatible }, CancellationToken.None);
        Assert.Equal(Outcome.Refused, answer.Outcome);
        Assert.Contains("openai-compatible", answer.Raw);
    }

    [Fact]
    public async Task A_crash_is_broken()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var answer = await Inquiries.AskAsync(h.Fleet, Ask("stub:crash"), CancellationToken.None);
        Assert.Equal(Outcome.Broken, answer.Outcome);
    }

    [Fact]
    public async Task The_session_is_told_as_soon_as_the_run_exists_and_comes_back_with_the_answer_and_the_named_model_is_the_tier_that_ran()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var told = new List<string>();
        var answer = await new AgentInquirer(h.Fleet).InquireAsync(new InquiryAsk("stub", null, "stub-large", null, h.Dir.Path, "stub:say YES fine", Harness.Guard),
            session => { told.Add(session); return Task.CompletedTask; }, CancellationToken.None);

        Assert.Equal((Outcome.Pass, "YES fine", "stub-large"), (answer.Outcome, answer.LastMessage, answer.Tier));
        Assert.Equal([answer.Session!], told);
        Assert.True(File.Exists(Path.Combine(h.Home("a"), "conversations", answer.Session!)));
    }

    [Fact]
    public async Task A_run_that_reports_no_conversation_is_told_to_nobody_and_has_no_session_of_its_own_making()
    {
        var facts = System.Threading.Channels.Channel.CreateUnbounded<RunFact>();
        facts.Writer.TryWrite(new Said(h.Clock.Now, "YES fine"));
        facts.Writer.TryWrite(new Ended(h.Clock.Now, EndKind.Done, null));
        facts.Writer.Complete();
        var told = new List<string>();
        var agents = new OneRun(new Run(new AccountId("a"), "", facts.Reader, (_, _) => Task.CompletedTask, () => Task.CompletedTask, () => Task.CompletedTask));

        var answer = await Inquiries.AskAsync(agents, new Inquiry(TestAgents.Stub, null, h.Dir.Path, "x", Harness.Guard, Started: s => { told.Add(s); return Task.CompletedTask; }), CancellationToken.None);

        Assert.Empty(told);
        Assert.Null(answer.Session);
    }

    sealed class OneRun(Run run) : IAgents
    {
        public Ticket Admit(StartRequest request, Seating seat) => new Scheduler(new Daoris.Kernel.Tests.TestMachine(), new SystemClock()).Queue(new Daoris.Kernel.Ask(Daoris.Kernel.Ask.Session, seat.Session, seat.Role, seat.Patience));
        public IReadOnlyList<AgentInfo> Known => [];
        public Task<Run> StartAsync(StartRequest request, CancellationToken ct) => Task.FromResult(run);
        public Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null) => throw new NotSupportedException();
        public Task<bool> CancelInstallAsync(AgentId kind) => Task.FromResult(false);
        public Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task An_agent_kind_nobody_knows_is_refused_naming_it_and_no_session_is_told()
    {
        var told = new List<string>();
        var answer = await new AgentInquirer(h.Fleet).InquireAsync(new InquiryAsk("no-such-agent", null, null, null, h.Dir.Path, "x", Harness.Guard),
            session => { told.Add(session); return Task.CompletedTask; }, CancellationToken.None);

        Assert.Equal(Outcome.Refused, answer.Outcome);
        Assert.Contains("no-such-agent", answer.Raw);
        Assert.Empty(told);
        Assert.Null(answer.Session);
    }

    [Fact]
    public async Task The_run_starts_in_the_agents_read_mode()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        await Inquiries.AskAsync(h.Fleet, Ask("anything"), CancellationToken.None);
        Assert.Equal("read", ModeOf("a"));
    }

    [Fact]
    public async Task Every_permission_ask_is_denied()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var answer = await Inquiries.AskAsync(h.Fleet, Ask("stub:allowkeys"), CancellationToken.None);
        Assert.Equal((Outcome.Pass, "answers: no no no"), (answer.Outcome, answer.LastMessage));
    }

    [Fact]
    public async Task The_account_given_is_the_one_the_run_starts_under()
    {
        await h.SignedIn(TestAgents.Stub, "a");
        var b = await h.SignedIn(TestAgents.Stub, "b");
        await Inquiries.AskAsync(h.Fleet, Ask("anything") with { Account = b }, CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(h.Home("b"), "mode")));
        Assert.False(File.Exists(Path.Combine(h.Home("a"), "mode")));
    }
}
