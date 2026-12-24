using System.Text.Json;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>The extensions on the bus, for one opening of the record: it tells the list as it stands and keeps each service an extension brought reading.
/// None of them holds up the window, and one that fails takes nothing else with it. What becomes of a message whose reader is gone is the kernel's to
/// decide (note 100). This only opens the reader again and says when it is away.</summary>
sealed class ExtensionService(RecordWrites writes, Extensions installed, Composition system, IReadOnlyDictionary<string, Handle> members,
    Func<long, Handle> attach, CancellationToken closing)
{
    /// <summary>How long a service has to end its reading once its handle is gone.</summary>
    internal static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);

    /// <summary>The failure in a row after which nobody is left waiting for a service. It is opened again all the same.</summary>
    internal const int Unreliable = 3;

    Handle Handle => writes.Handle;
    readonly SemaphoreSlim telling = new(1);
    readonly Lock gate = new();
    readonly Dictionary<string, string> stopped = [];
    readonly Dictionary<string, Handle> readers = [];
    readonly Dictionary<string, Task> attended = [];
    string? told;

    public async Task OpenAsync()
    {
        await ReleaseAsync().ConfigureAwait(false);
        await TellAsync().ConfigureAwait(false);
        foreach (var service in system.Services)
        {
            var name = service.Member.Name;
            lock (gate) readers[name] = members[name];
            // Off this thread: what a service does before its first await is not the host's to wait for.
            attended.Add(name, Task.Run(() => AttendAsync(service), CancellationToken.None));
        }
    }

    Task SendAsync(string kind, string subject, string body) =>
        writes.RetryAsync(() => Handle.SendAdmittedAsync(new(kind, subject) { Body = body }), closing);

    /// <summary>The kernel refuses whoever waits for this reader alone, and whoever asks it next, until it is back.</summary>
    Task AwayAsync(long consumer, string service, string why) =>
        SendAsync(Kinds.ConsumerAway, service, JsonSerializer.Serialize(new { consumer, reason = $"the service {service} is not running. {why}" }));

    /// <summary>Settle the groups of services that do not read in this start. The kernel says which service each group is of, whichever consumer of it made
    /// the group, and the lists of the record say whose service that was. One that went with its extension has its groups ended, and the name is free for the
    /// next. One whose extension is listed but failed is away: its groups keep their place and their plain messages for when it is mended, and only the
    /// requests are refused.</summary>
    async Task ReleaseAsync()
    {
        const string watch = "extensions.lists";
        try
        {
            Dictionary<long, (string Extension, string Service)> speakers = [];
            var through = await Handle.DeclareAndJoinAsync(watch, [ExtensionProtocol.Listed], fromStart: true, closing).ConfigureAwait(false);
            while (await Handle.ReadThroughAsync(watch, through).WaitAsync(closing).ConfigureAwait(false) is { Message.Message: var listed })
                foreach (var entry in JsonSerializer.Deserialize<ExtensionList>(listed.Body, Messages.Json)!.Extensions)
                foreach (var part in entry.Parts)
                    if (part is { Consumer: { } consumer, Name: { } service }) speakers[consumer] = (entry.Name, service);
            await SendAsync(Kinds.GroupLeave, watch, JsonSerializer.Serialize(new { group = watch, consumer = Handle.Consumer })).ConfigureAwait(false);
            Dictionary<long, (string Service, string Why)> away = [];
            foreach (var (group, by) in Handle.GroupsAtOpen)
            {
                if (!speakers.TryGetValue(by, out var owner)) continue;
                var now = system.Extensions.FirstOrDefault(e => e.Name == owner.Extension);
                if (now is null || now.State != ExtensionState.Failed && now.Parts.All(p => p.Contract != "services" || p.Name != owner.Service))
                    await SendAsync(Kinds.GroupEnd, group, JsonSerializer.Serialize(new { group })).ConfigureAwait(false);
                else if (system.Services.All(s => s.Member.Name != owner.Service)) away[by] = (owner.Service, now.Problem ?? $"{now.Name} failed.");
            }
            foreach (var (by, (service, why)) in away) await AwayAsync(by, service, why).ConfigureAwait(false);
        }
        catch when (closing.IsCancellationRequested) { }
    }

    /// <summary>Keep one service reading until this opening ends. One that fails is detached: the kernel ends what it had begun as interrupted and has the rest
    /// ready for its next reader. After a growing pause it is opened again as the same consumer, so whoever asked it meanwhile is served, up to the deadline
    /// they gave. From the third failure in a row the kernel is told that it is away.</summary>
    async Task AttendAsync(IService service)
    {
        var name = service.Member.Name;
        var reader = members[name];
        for (var failures = 0; ;)
        {
            string why;
            try
            {
                var reading = await service.OpenAsync(reader, closing).ConfigureAwait(false);
                // It is back once it has read for as long as the pause before it. One that falls sooner has been failing all along.
                if (failures > 0)
                {
                    await reading.WaitAsync(writes.Pause(failures), writes.Clock, closing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    if (!reading.IsCompleted && !closing.IsCancellationRequested)
                    {
                        failures = 0;
                        lock (stopped) stopped.Remove(name);
                        await SayAsync(TellAsync).ConfigureAwait(false);
                    }
                }
                await reading.ConfigureAwait(false);
                why = $"Its service {name} ended before Daoris did.";
            }
            catch (Exception e) { why = e.Message; }
            if (closing.IsCancellationRequested) return;   // its handle went first
            await reader.DisposeAsync().ConfigureAwait(false);
            lock (stopped) stopped[name] = why;
            failures++;
            if (failures >= Unreliable) await SayAsync(() => AwayAsync(reader.Consumer, name, why)).ConfigureAwait(false);
            await SayAsync(TellAsync).ConfigureAwait(false);
            await Task.Delay(writes.Pause(failures), writes.Clock, closing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            // Closing is cancelled before the readers are let go, so Close misses none.
            lock (gate)
            {
                if (closing.IsCancellationRequested) return;
                readers[name] = reader = attach(reader.Consumer);
            }
        }
    }

    /// <summary>A record or a list that cannot be reached now does not stop a service from being opened again. The next change tells what this could not.</summary>
    async Task SayAsync(Func<Task> say)
    {
        try { await say().ConfigureAwait(false); }
        catch (Exception e) when (e is RecordWrites.Expired || Extensions.Refuses(e) || closing.IsCancellationRequested) { }
    }

    /// <summary>What takes part in this start, then what the list holds for the next. A list that says nothing new is not told again.</summary>
    public async Task TellAsync()
    {
        await telling.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            var listed = await installed.ListAsync(CancellationToken.None).ConfigureAwait(false);
            Dictionary<string, string> failures;
            lock (stopped) failures = new(stopped);
            bool Listed(ExtensionEntry entry) => listed.Any(l => l.Enabled && l.Name == entry.Name && l.Content == entry.Content);
            ExtensionEntry Now(ExtensionEntry entry)
            {
                // A later extension may have taken this one's service out of the start. It has no consumer then.
                entry = entry with { Parts = [.. entry.Parts.Select(p => p.Contract == "services" && members.TryGetValue(p.Name!, out var member)
                    ? p with { Consumer = member.Consumer, Serves = system.Services.First(s => s.Member.Name == p.Name).Member.Served } : p)] };
                var why = entry.Parts.Where(p => p.Contract == "services").Select(p => failures.GetValueOrDefault(p.Name!)).FirstOrDefault(p => p is not null);
                if (why is not null) entry = entry with { State = ExtensionState.Failed, Problem = why };
                return Listed(entry) ? entry : entry with { State = ExtensionState.Leaving };
            }
            var next = listed.Where(l => !l.Enabled || system.Extensions.All(e => e.Name != l.Name || e.Content != l.Content))
                .Select(l => new ExtensionEntry(l.Name, l.Version, l.Content, l.Enabled ? ExtensionState.Next : ExtensionState.Off, [.. l.Extends.Select(contract => new ExtensionPart(contract))]));
            var list = new ExtensionList([.. system.Extensions.Select(Now), .. next]);
            var body = JsonSerializer.Serialize(list, Messages.Json);
            if (body == told) return;
            await SendAsync(ExtensionProtocol.Listed, "extensions", body).ConfigureAwait(false);
            told = body;
        }
        catch when (closing.IsCancellationRequested) { }
        finally { telling.Release(); }
    }

    /// <summary>The person's own edits of the list, from the window or its console. They stay off the bus: no agent can ask for one.</summary>
    public async Task<PressReply> PressAsync(PressRequest press)
    {
        try
        {
            var entry = press.Verb switch
            {
                "install" when press.Field("path") is { Length: > 0 } folder => await installed.InstallAsync(folder, closing).ConfigureAwait(false),
                "remove" when press.Field("name") is { Length: > 0 } name => await installed.RemoveAsync(name, closing).ConfigureAwait(false),
                "enable" or "disable" when press.Field("name") is { Length: > 0 } name =>
                    await installed.SwitchAsync(name, press.Verb == "enable", closing).ConfigureAwait(false),
                _ => null,
            };
            if (entry is null) return PressReply.Denied("views.invalid");
            await TellAsync().ConfigureAwait(false);
            return new(Outcome: new($"extensions.done.{press.Verb}", new Dictionary<string, string> { ["name"] = entry.Name }));
        }
        catch (Exception e) when (Extensions.Refuses(e))
        {
            return PressReply.Denied("extensions.refused", e.Message);
        }
    }

    /// <summary>Detach every service, then wait for its reading. One that stays past its time ends the host and is named: its code
    /// still runs, and nothing may open beside it.</summary>
    public async Task CloseAsync()
    {
        Handle[] open;
        lock (gate) open = [.. readers.Values];
        foreach (var reader in open) await reader.DisposeAsync().ConfigureAwait(false);
        try { await Task.WhenAll(attended.Values).WaitAsync(Grace, writes.Clock).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            throw new TimeoutException($"The extension service {string.Join(", ", attended.Where(a => !a.Value.IsCompleted).Select(a => a.Key))} did not stop.");
        }
        finally { await Handle.DisposeAsync().ConfigureAwait(false); }
    }
}
