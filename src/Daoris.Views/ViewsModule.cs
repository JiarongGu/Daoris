using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Shenora;
using Shenora.Core.Events;
using Shenora.Core.Ipc;

namespace Daoris.Views;

/// <summary>The owner's seat: the views and the owner's actor. Only the page the desktop loaded reaches the module made from it, so a press through it is
/// the owner's (D380); the host's pipe is anonymous and never holds one.</summary>
public sealed record Seat(ViewService Views, Actor Owner);

/// <summary>Views as a Shenora IPC module. `OPEN { place }` answers the place's snapshot, `PRESS { row, verb, payload, version }` answers the row as it now
/// stands or the refusal's words, and each change of the place is pushed as the event `CHANGE`. It judges nothing: the rows are the units'.</summary>
public sealed class ViewsModule : ModuleBase, IDisposable
{
    public const string Name = "VIEWS", ChangeEvent = "CHANGE", AnnounceEvent = "ANNOUNCE", GotoEvent = "GOTO";

    readonly Seat seat;
    readonly IEventBus bus;
    readonly SemaphoreSlim writing = new(1, 1);
    readonly Dictionary<string, long> sent = [];
    readonly CancellationTokenSource stop = new();
    string? place;
    string told = "[]";   // the waits last told to the page
    int tail = Places.Tail;
    long seq;

    public ViewsModule(Seat seat, IEventBus bus) : base(events: bus)
    {
        this.seat = seat;
        this.bus = bus;
        _ = PushAsync(stop.Token);
    }

    public override string ModuleName => Name;

    protected override async Task<object?> RouteMessageAsync(IpcRequest request, IModuleContext context, CancellationToken ct)
    {
        switch (request.Type)
        {
            case "OPEN":
                var open = request.Payload?.Deserialize<OpenRequest>(Messages.Json) ?? throw new ShenoraException("VIEWS_NO_PLACE");
                return Palette.Is(open.Place) ? await PaletteAsync(open, ct) : await SnapshotAsync(open.Place, Math.Clamp(open.Tail ?? Places.Tail, 1, 5000), ct);
            case "LOOK":   // the window in front or behind; the answer is the page's proof that the host hears it
                seat.Views.Front((request.Payload?.Deserialize<LookRequest>(Messages.Json) ?? throw new ShenoraException("VIEWS_BAD_LOOK")).Front);
                return Element(new { });
            case "SHUT":   // the palette closed: a press on one of its rows goes nowhere any more
                seat.Views.Shut((request.Payload?.Deserialize<ShutRequest>(Messages.Json) ?? throw new ShenoraException("VIEWS_NO_PLACE")).Place);
                return Element(new { });
            case "PRESS":
                var press = request.Payload?.Deserialize<PressRequest>(Messages.Json) ?? throw new ShenoraException("VIEWS_BAD_PRESS");
                if (!await ShownAsync(press.Row, ct)) return Element(new PressReply(null, new Words("views.refused.place")));   // a press acts on the place the window shows, nothing else
                var answer = await seat.Views.PressAsync(seat.Owner, new Press(press.Row, press.Verb, press.Payload, press.Version), ct);
                return Element(new PressReply(answer.Row, answer.Refusal));
            default:
                throw UnknownType(request);
        }
    }

    /// <summary>Serialised as the contract says, so the wire's names and enums are the page's types and not the framework's defaults.</summary>
    static JsonElement Element<T>(T value) => JsonSerializer.SerializeToElement(value, Messages.Json);

    async Task<bool> ShownAsync(string row, CancellationToken ct)
    {
        await writing.WaitAsync(ct);
        try { return sent.ContainsKey(row) || seat.Views.Routed(row); }   // a row of the place shown, or of the palette shown: a press on that is the window's own
        finally { writing.Release(); }
    }

    /// <summary>The palette's rows for the words typed. They are not the place shown: the open place, its rows sent and its changes pushed, is left as it is.</summary>
    async Task<JsonElement> PaletteAsync(OpenRequest open, CancellationToken ct)
    {
        await writing.WaitAsync(ct);
        try
        {
            var rows = seat.Views.Compose(open.Place, seat.Views.Since, 1, open.Query ?? "", open.Lang ?? "en");
            return Element(new SnapshotMsg(open.Place, 0, [.. rows.Values]));
        }
        finally { writing.Release(); }
    }

    async Task<JsonElement> SnapshotAsync(string name, int tail, CancellationToken ct)
    {
        if (!Places.Exists(name)) throw new ShenoraException("VIEWS_NO_PLACE", "place", name);
        await writing.WaitAsync(ct);
        try
        {
            this.tail = tail;
            var rows = seat.Views.Compose(name, seat.Views.Since, tail);
            place = name;
            seat.Views.Viewing(name);
            sent.Clear();
            foreach (var row in rows.Values) sent[row.Id] = row.Version;
            return Element(new SnapshotMsg(name, ++seq, [.. rows.Values]));
        }
        finally { writing.Release(); }
    }

    /// <summary>Each time a unit's rows change, what differs from what was sent is pushed as one change.</summary>
    async Task PushAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var next = seat.Views.Changed();   // taken before the rows are read, so a change during the read is not missed
                await writing.WaitAsync(ct);
                try
                {
                    if (place is not null)
                    {
                        var rows = seat.Views.Compose(place, seat.Views.Since, tail);
                        var upsert = rows.Values.Where(r => !sent.TryGetValue(r.Id, out var v) || v < r.Version).ToList();
                        var remove = sent.Where(s => !rows.ContainsKey(s.Key)).Select(s => new Gone(s.Key, s.Value + 1)).ToList();
                        if (upsert.Count > 0 || remove.Count > 0)
                        {
                            foreach (var row in upsert) sent[row.Id] = row.Version;
                            foreach (var gone in remove) sent.Remove(gone.Id);
                            await bus.EmitAsync(Name, ChangeEvent, Element(new ChangeMsg(++seq, upsert, remove)));
                        }
                    }
                }
                finally { writing.Release(); }
                await AnnounceAsync();
                await next.WaitAsync(ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>The waits not yet shown, told when the list changes (the page draws a toast for each), and the places a click on a notice asked to open, told once each.</summary>
    async Task AnnounceAsync()
    {
        var waits = seat.Views.Announce().Waits;
        var signature = JsonSerializer.Serialize(waits.Select(w => (w.Row, w.Opens)));
        if (signature != told)
        {
            told = signature;
            await bus.EmitAsync(Name, AnnounceEvent, Element(new AnnounceMsg(waits)));
        }
        foreach (var go in seat.Views.TakeGoes()) await bus.EmitAsync(Name, GotoEvent, Element(new GotoMsg(go)));
    }

    /// <summary>Ends the push loop. It does not wait for it: the window's thread disposes the module, and the loop's continuations may be waiting for that thread.</summary>
    public void Dispose() => stop.Cancel();
}
