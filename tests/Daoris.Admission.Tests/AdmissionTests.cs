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
    readonly SqliteStore store = new(":memory:");
    readonly CancellationTokenSource bound = new(TimeSpan.FromSeconds(15));
    Microkernel kernel = null!;
    FakeLoad load = null!;
    Handle caller = null!;
    Task services = null!;

    public async Task InitializeAsync()
    {
        kernel = Microkernel.Open(store, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);
        var hal = kernel.Attach(kernel.Members[0]);
        caller = kernel.Attach(kernel.Members[1]);
        load = new(files, clock) { MemoryAvailable = 0, Busy = 0 };
        var programs = new FakeProcesses(files) { Clock = clock };
        programs.Register("work", Behaviour.Run);
        var platform = await HalService.OpenAsync(hal, files, programs, load, 2, FakeClock.Lease, clock, bound.Token);
        var running = platform.RunAsync();
        var service = await AdmissionService.OpenAsync(kernel.Attach(kernel.Members[2]), "/home", FakeClock.Lease, clock, bound.Token);
        services = Task.WhenAll(running, service.RunAsync());
    }

    public async Task DisposeAsync()
    {
        await kernel.DisposeAsync();
        await services.WaitAsync(bound.Token);
        store.Dispose();
        bound.Dispose();
    }

    Task<Ticket> Ask(string session, string repository = "r", string kind = "program", string key = "compile",
        long memory = 10, double processors = 0.1, TimeSpan? span = null) =>
        AdmissionService.AskAsync(caller, new(kind, key, repository, session, new(memory, processors), span),
            clock.Now + FakeClock.Lease, bound.Token).WaitAsync(bound.Token);

    async Task Beat(TimeSpan span)
    {
        await clock.UntilWaiting(clock.Now + AdmissionService.Beat, bound.Token);
        clock.Now += span;
    }

    [Fact]
    public async Task First_of_each_family_goes_and_a_beat_promotes_only_work_that_fits()
    {
        using var one = await Ask("1");
        using var two = await Ask("2", kind: "session");
        Assert.True(one.Granted.IsCompletedSuccessfully && two.Granted.IsCompletedSuccessfully);
        using var large = await Ask("3", memory: 30);
        using var small = await Ask("4");
        Assert.Equal("memory", small.Wait?.Reading);
        Assert.Contains("1", small.Wait!.Behind);
        load.MemoryAvailable = 30;
        await Beat(AdmissionService.Beat);
        await small.Granted.WaitAsync(bound.Token);
        Assert.False(large.Granted.IsCompleted);
        Assert.Equal(0, large.Wait!.Available);
    }

    [Fact]
    public async Task Detaching_during_the_first_lease_request_ends_the_service_cleanly()
    {
        using var record = new SqliteStore(":memory:");
        await using var bus = Microkernel.Open(record, clock, new([Attrs.None, Attrs.None, Attrs.None],
            [new(0, Effect.Allow, new("*", []))]), FakeClock.Retry, FakeClock.Lease);
        var hal = bus.Attach(bus.Members[0]);
        var sender = bus.Attach(bus.Members[1]);
        var member = bus.Attach(bus.Members[2]);
        await hal.DeclareAndJoinAsync("hal", [HalProtocol.OpenLease], 1, FakeClock.Lease, until: bound.Token);
        var service = await AdmissionService.OpenAsync(member, "/home", FakeClock.Lease, clock, bound.Token);
        var running = service.RunAsync();
        var ask = AdmissionService.AskAsync(sender, new("session", "driver", "repo", "s"), clock.Now + FakeClock.Lease, bound.Token);
        Assert.Equal(HalProtocol.OpenLease, (await hal.ReadAsync(bound.Token))!.Message.Message.Kind);
        await member.DisposeAsync();
        await sender.DisposeAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => ask.WaitAsync(bound.Token));
        await running.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Later_traffic_cannot_push_back_the_beat_of_an_existing_wait()
    {
        using var held = await Ask("1");
        using var waiting = await Ask("2");
        var due = clock.Now + AdmissionService.Beat;
        await clock.UntilWaiting(due, bound.Token);
        clock.Now += AdmissionService.Beat / 2;
        using var later = await Ask("3");
        using var last = await Ask("4"); // The loop has finished handling the previous ask.
        Assert.Equal(due, clock.NextDue);
        load.MemoryAvailable = 20;
        clock.Now = due;
        await waiting.Granted.WaitAsync(bound.Token);
    }

    [Fact]
    public async Task Every_grant_reorders_by_repository_then_session_then_age()
    {
        using var busy = await Ask("same");
        using var oldest = await Ask("same");
        using var older = await Ask("other");
        using var newer = await Ask("third");
        using var outside = await Ask("elsewhere", "b");
        load.MemoryAvailable = 20;
        await Beat(AdmissionService.Beat);
        await outside.Granted.WaitAsync(bound.Token);
        foreach (var (winner, next) in new[] { (outside, older), (older, newer), (newer, oldest) })
        {
            Assert.False(next.Granted.IsCompleted);
            winner.Dispose();
            await next.Granted.WaitAsync(bound.Token);
        }
    }

    [Fact]
    public async Task Unchanged_counters_keep_new_grants_charged_then_busy_time_and_the_asks_own_span_decide()
    {
        load.MemoryAvailable = 1000;
        load.Processors = 2;
        using var busy = await Ask("1", processors: 1.5);
        using var next = await Ask("2", processors: 1, span: AdmissionService.Beat * 2);
        Assert.Equal("processors", next.Wait?.Reading);
        Assert.Equal(0.5, next.Wait!.Available);
        load.Busy = 1;
        clock.Now += AdmissionService.Beat;
        using var other = await Ask("3");
        Assert.Equal(0, other.Wait!.Available);
        Assert.False(next.Granted.IsCompleted);
        await Beat(AdmissionService.Beat);
        var grant = await next.Granted.WaitAsync(bound.Token);
        Assert.True(grant.Squeezed);
        Assert.Equal(AdmissionService.Beat * 6, grant.Bound);
        Assert.False(other.Granted.IsCompleted);
    }

    [Fact]
    public async Task Only_completed_measurements_return_after_restart_with_the_largest_of_the_last_three_per_key()
    {
        foreach (var peak in new[] { 900, 200, 100, 50, 800 })
        {
            using var ticket = await Ask("s");
            ticket.Track("job");
            clock.Now += TimeSpan.FromSeconds(2);
            ticket.Finished("job", new GroupUsage(0, peak, TimeSpan.FromSeconds(1), 0));
            clock.Now += TimeSpan.FromSeconds(2); // A slow settlement is outside the measured group lifetime.
            if (peak == 800) ticket.Dispose();
            else ticket.Complete();
            await ticket.Released.WaitAsync(bound.Token);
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
        clock.Now += TimeSpan.FromSeconds(1);
        using var small = await Ask("five", key: "lint");
        Assert.Equal(0.55, Assert.IsType<RoomWait>(learned.Wait).Need, 6);
        Assert.True(small.Granted.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Memory_already_in_a_live_group_is_not_charged_twice()
    {
        const long mib = 1L << 20;
        using var held = await Ask("one", memory: 10 * mib);
        var hal = new HalClient(caller);
        var deadline = clock.Now + FakeClock.Lease;
        var group = (await hal.OpenGroupAsync("job", deadline, cancel: bound.Token)).Value!.Group;
        held.Track(group);
        var started = await hal.StartAsync("work", ["alloc 7; print ready; hang"], "/", new Dictionary<string, string>(),
            deadline, group: group, cancel: bound.Token);
        using var streams = started.Value!.Streams!;
        Assert.Equal("ready", await new StreamReader(streams.Output).ReadLineAsync(bound.Token));
        load.MemoryAvailable = 13 * mib;
        using var large = await Ask("large", memory: 11 * mib);
        Assert.Equal(10 * mib, large.Wait!.Available);
        using var fits = await Ask("fits", memory: 10 * mib);
        Assert.True(fits.Granted.IsCompletedSuccessfully);
        held.Finished(group, (await hal.EndGroupAsync(group, deadline, bound.Token)).Value);
    }
}
