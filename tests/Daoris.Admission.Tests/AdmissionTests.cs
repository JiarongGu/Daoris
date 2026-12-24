using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;

namespace Daoris.Admission.Tests;

public sealed class AdmissionTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly MemoryFiles files = new();
    readonly Kernel.Tests.CommitStore store = new();
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(15));
    Microkernel kernel = null!;
    FakeLoad load = null!;
    Handle caller = null!;
    AdmissionService service = null!;
    Task services = null!;
    readonly Port port = new();
    FakeProcesses programs = null!;

    sealed class Port : ILoad
    {
        public FakeLoad Load = null!;
        public Action? AtReading;
        public MachineLoad Machine()
        {
            AtReading?.Invoke();
            return Load.Machine();
        }
    }

    Microkernel Bus(IStore record) =>
        Microkernel.Open(record, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);

    public async Task InitializeAsync()
    {
        kernel = Bus(store);
        var hal = kernel.Attach(kernel.Members[0]);
        caller = kernel.Attach(kernel.Members[1]);
        port.Load = load = new(clock) { MemoryAvailable = 0, Busy = 0 };
        programs = new(files) { Clock = clock };
        var platform = await HalService.OpenAsync(hal, files, programs, port, 2, FakeClock.Lease, clock, bound.Token);
        var running = platform.RunAsync();
        service = await AdmissionService.OpenAsync(kernel.Attach(kernel.Members[2]), "/agent-home", FakeClock.Lease, clock, bound.Token);
        services = Task.WhenAll(running, service.RunAsync());
    }

    public async Task DisposeAsync()
    {
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        store.Dispose();
        bound.Dispose();
    }

    async Task<Ticket> Ask(string session, string repository = "r", string kind = "program", string key = "compile",
        long memory = 10, double processors = 0.1, TimeSpan? span = null)
    {
        var ticket = await AdmissionService.AskAsync(caller, new(kind, key, repository, session, new(memory, processors), span),
            clock.Now + FakeClock.Lease, bound.Token).WaitAsync(bound.Token);
        await ticket.FirstLook.WaitAsync(bound.Token);
        return ticket;
    }

    async Task Beat(TimeSpan span)
    {
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
        clock.Now += span;
    }

    async Task<(Handle Hal, Handle Sender, Handle Member, Task Running)> WithManualHal(Microkernel bus)
    {
        var hal = bus.Attach(bus.Members[0]);
        var sender = bus.Attach(bus.Members[1]);
        var member = bus.Attach(bus.Members[2]);
        await hal.DeclareAndJoinAsync("hal", [HalProtocol.OpenLease, HalProtocol.Load], 1, FakeClock.Lease, until: bound.Token);
        var service = await AdmissionService.OpenAsync(member, "/agent-home", FakeClock.Lease, clock, bound.Token);
        return (hal, sender, member, service.RunAsync());
    }

    [Fact]
    public async Task Neither_opening_costs_nor_taking_load_holds_its_ask_or_the_next_ask_open()
    {
        using var record = new SqliteStore(":memory:");
        await using var bus = Bus(record);
        var (hal, sender, member, running) = await WithManualHal(bus);
        Task<Ticket> Queue(string id) => AdmissionService.AskAsync(sender, new("program", "build", "repo", id),
            clock.Now + FakeClock.Lease, bound.Token);
        try
        {
            var first = Queue("one");
            var open = (await hal.ReadAsync(bound.Token))!;
            Assert.DoesNotContain(record.Load().Takes, t => t.Taker == member.Consumer);
            using var one = await first.WaitAsync(bound.Token);
            using var two = await Queue("two").WaitAsync(bound.Token);
            Assert.False(one.FirstLook.IsCompleted);
            var lease = await new HalClient(caller).OpenLeaseAsync("/work", clock.Now + FakeClock.Lease, cancel: bound.Token);
            await hal.Acknowledge(open.Receipt, new Message(HalProtocol.Done, open.Message.Message.Subject), lease.Value);
            var reading = (await hal.ReadAsync(bound.Token))!;
            using var groups = reading.Attachment;
            Assert.Equal(HalProtocol.Load, reading.Message.Message.Kind);
            Assert.DoesNotContain(record.Load().Takes, t => t.Taker == member.Consumer);
            using var three = await Queue("three").WaitAsync(bound.Token);
            Assert.False(one.Granted.IsCompleted);
            Assert.False(two.Granted.IsCompleted);
            Assert.False(three.FirstLook.IsCompleted);
            two.Dispose();
            three.Dispose();
            Assert.True(two.Granted.IsCanceled);
            var sample = await new HalClient(caller).LoadAsync([], clock.Now + FakeClock.Lease, bound.Token);
            await hal.Acknowledge(reading.Receipt, new Message(HalProtocol.Done, HalProtocol.Machine), sample.Value);
            await one.Granted.WaitAsync(bound.Token);
        }
        finally
        {
            await member.DisposeAsync();
            await running.WaitAsync(bound.Token);
        }
    }

    [Fact]
    public async Task Detaching_during_the_first_lease_request_retires_the_acknowledged_ticket()
    {
        using var record = new SqliteStore(":memory:");
        await using var bus = Bus(record);
        var (hal, sender, member, running) = await WithManualHal(bus);
        var ask = AdmissionService.AskAsync(sender, new("session", "driver", "repo", "s"), clock.Now + FakeClock.Lease, bound.Token);
        Assert.Equal(HalProtocol.OpenLease, (await hal.ReadAsync(bound.Token))!.Message.Message.Kind);
        await member.DisposeAsync();
        await sender.DisposeAsync();
        await running.WaitAsync(bound.Token);
        using var ticket = await ask.WaitAsync(bound.Token);
        Assert.True(ticket.Granted.IsCanceled);
        Assert.True(ticket.FirstLook.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_failed_first_cost_read_retires_its_ticket_and_the_next_ask_can_open_costs()
    {
        var path = FilePath.Parse("/agent-home/admission/costs.json");
        await files.CreateFolderAsync(path);
        using var failed = await Ask("one");
        Assert.True(failed.Granted.IsCanceled);
        await files.DeleteAsync(path);
        using var retry = await Ask("two");
        Assert.True(retry.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_rolled_back_ticket_answer_returns_the_take_for_an_immediate_retry()
    {
        var attempts = 0;
        store.Writing = changes =>
        {
            if (changes.Messages.Any(m => m.Message.Kind == "admission.ticket@1") && ++attempts == 1)
                throw new IOException("answer rolled back");
        };
        using var retry = await Ask("one");
        Assert.True(retry.Granted.IsCompletedSuccessfully);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task A_failed_cost_write_keeps_the_sample_and_the_service()
    {
        using var place = await Ask("one");
        await files.CreateFolderAsync(FilePath.Parse("/agent-home/admission/costs.json"));
        place.Learn(place.Ask.Key, new(100, 0));
        place.Dispose();
        using var held = await Ask("two", key: "other");
        using var learned = await Ask("three");
        Assert.Equal(110, learned.Wait!.Need);
    }

    [Fact]
    public async Task Only_completed_measurements_return_after_restart_with_the_largest_of_the_last_three_per_key()
    {
        foreach (var peak in new[] { 900, 200, 100, 50, 800 })
        {
            using var ticket = await Ask("s");
            if (peak != 800) ticket.Learn(ticket.Ask.Key, new(peak, 0.5));
        }
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        await InitializeAsync();
        using var first = await Ask("one", key: "other");
        using var learned = await Ask("two");
        Assert.Equal(220, learned.Wait!.Need, 6);
        using var different = await Ask("three", key: "lint");
        Assert.Equal(10, different.Wait!.Need);
        using var session = await Ask("four", kind: "session");
        Assert.True(session.Granted.IsCompletedSuccessfully);
        load.MemoryAvailable = 1000;
        load.Busy = 0.95;
        await Beat(Scheduler.Beat);
        using var small = await Ask("five", key: "lint");
        Assert.Equal(0.55, Assert.IsType<RoomWait>(learned.Wait).Need, 6);
        Assert.True(small.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Live_usage_offsets_only_the_matching_charge_over_the_same_interval()
    {
        const long mib = 1L << 20;
        load.Processors = 2;
        load.Busy = 0.25;
        using var held = await Ask("one", memory: 10 * mib, processors: 1);
        var hal = new HalClient(caller);
        var deadline = clock.Now + FakeClock.Lease;
        const string group = "job";
        (await hal.OpenGroupAsync(group, deadline, bound.Token)).Check();
        held.Track(group);
        programs.Register("work", (io, ct) =>
        {
            // Grow as Hal reads the machine. Only the next look may credit these bytes.
            port.AtReading = () => { io.Commit(mib); port.AtReading = null; };
            return Behaviour.Run(io, ct);
        });
        await files.CreateFolderAsync(FilePath.Parse("/work"));
        var started = await hal.StartAsync("work", ["alloc 7; busy 250; print ready; hang"], "/work", new Dictionary<string, string>(),
            default, deadline, group: group, cancel: bound.Token);
        using var streams = started.Value!.Streams!;
        Assert.Equal("ready", await new StreamReader(streams.Output).ReadLineAsync(bound.Token));
        load.MemoryAvailable = 13 * mib;
        var shortGap = TimeSpan.FromMilliseconds(1);
        clock.Now += shortGap;
        using var large = await Ask("large", memory: 12 * mib);
        Assert.Equal(10 * mib, large.Wait!.Available);
        using var early = await Ask("early", processors: 2);
        Assert.Equal(1, early.Wait!.Available);
        clock.Now += Scheduler.Beat - shortGap;
        using var cpu = await Ask("cpu", processors: 1);
        Assert.Equal(0.75, cpu.Wait!.Available);
        Assert.Equal(11 * mib, large.Wait!.Available);
        using var fits = await Ask("fits", memory: 11 * mib, processors: 0.75);
        Assert.True(fits.Granted.IsCompletedSuccessfully);
        fits.Dispose();
        using var fence = await Ask("fence", memory: 100 * mib);
        await clock.UntilWaiting(clock.Now + shortGap, bound.Token);
        clock.Now += shortGap;
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
        Assert.Equal(0.75, cpu.Wait!.Available);
        await Beat(Scheduler.Beat);
        await clock.UntilWaiting(clock.Now + Scheduler.Beat, bound.Token);
        Assert.Equal(0.5, cpu.Wait!.Available); // No more processor time in the second interval.
        await hal.EndGroupAsync(group, deadline, bound.Token);
        held.Finished(group);
    }

    [Fact]
    public async Task A_session_asks_again_for_another_maker_and_nobody_gets_its_place_in_between()
    {
        using var working = await Ask("working", kind: "session", key: "one");
        using var waiting = await Ask("waiting", kind: "session", key: "one");
        var moved = await AdmissionService.AskAsync(caller, new("session", "two", "r", "working"), clock.Now + FakeClock.Lease, bound.Token);
        working.GiveWayTo(moved);
        await moved.Granted.WaitAsync(bound.Token);
        Assert.False(waiting.Granted.IsCompleted);
        moved.Dispose();
        await waiting.Granted.WaitAsync(bound.Token);
    }

    /// <summary>What ran at a site is not in the reading. Its few bytes here would let the next runs start all at once.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_program_teaches_its_cost_only_where_all_of_it_was_measured(bool there)
    {
        const string path = "/agent-home/admission/costs.json";
        programs.Sites = new();
        programs.Register("work", (io, _) =>
        {
            io.Commit(1 << 20);
            clock.Now += TimeSpan.FromSeconds(1);
            return Task.FromResult(0);
        });
        await files.CreateFolderAsync(FilePath.Parse("/work"));
        using var lifetime = new CancellationTokenSource();
        var runner = new ProgramRunner(new(caller, clock, FakeClock.Lease, FakeClock.Retry), lifetime, acknowledgeExitFirst: true);
        await runner.RunAsync(new("program", "work", "r", "s", Span: TimeSpan.FromMinutes(1)), "work", async run =>
        {
            var program = (await run.StartAsync(["work"], "/work", new Dictionary<string, string>(), default, there ? FakeSites.Garden : null)).OrThrow()!;
            using var streams = program.Streams!;
            await streams.Output.CopyToAsync(Stream.Null, run.Until); // It ends with the program.
            run.Passed();
            return true;
        }, bound.Token).WaitAsync(bound.Token);
        using var after = await Ask("after"); // The sample was applied before this look.
        Assert.Equal(there, await files.ReadAsync(FilePath.Parse(path)) is null);
    }
}
