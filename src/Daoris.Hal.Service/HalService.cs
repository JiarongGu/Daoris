using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The one holder of the platform on the bus (design 58). It reads the `hal` seat in order and carries out at most `many` acts at once, each
/// once every earlier act on its path, above it or under it has finished: a request of a known kind sent to `hal` it takes as its act starts, acts on
/// from the subject and attributes the gate read (handing the platform the take's token where it takes one), answers to its asker and settles; any other
/// request it answers Other; anything else it settles. What a take or a settling gives it is its own to dispose.</summary>
public sealed class HalService
{
    readonly Seat seat;
    readonly IFiles files;
    readonly int many;

    /// <summary><paramref name="many"/>, how many acts it carries out at once, is its opener's to give; below one is refused.</summary>
    public HalService(Seat seat, IFiles files, int many)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(many, 1);
        (this.seat, this.files, this.many) = (seat, files, many);
    }

    /// <summary>Runs until the seat's inbox ends and the acts in flight have finished.</summary>
    public async Task RunAsync()
    {
        using var free = new SemaphoreSlim(many);
        var flight = new List<(FilePath[] Reach, Task Finished)>();
        await free.WaitAsync().ConfigureAwait(false);
        await foreach (var d in seat.Inbox.ReadAllAsync().ConfigureAwait(false))
        {
            flight.RemoveAll(a => a.Finished.IsCompleted);
            var reach = Reach(d.Message.Message);
            Task[] earlier = [.. flight.Where(a => a.Reach.Any(p => reach.Any(q => p.IsUnder(q) || q.IsUnder(p)))).Select(a => a.Finished)];
            flight.Add((reach, Carry(d, earlier, free)));
            await free.WaitAsync().ConfigureAwait(false);
        }
        await Task.WhenAll(flight.Select(a => a.Finished)).ConfigureAwait(false);
    }

    async Task Carry(Delivery d, Task[] earlier, SemaphoreSlim free)
    {
        try
        {
            await Task.WhenAll(earlier).ConfigureAwait(false);
            await Serve(d).ConfigureAwait(false);
        }
        catch (Exception) { }   // one act's failure (a commit refused, an attachment failing as it closes) is its own; the others go on
        finally { free.Release(); }
    }

    async Task Serve(Delivery d)
    {
        var m = d.Message.Message;
        if (m.Request && d.Message.From is { } asker)
        {
            if (m.To != HalProtocol.Address || !HalProtocol.Acts.Contains(m.Kind))
                await Answer(d.Message, asker, (FileFaultKind.Other, $"Hal does {m.Kind} only when it is sent to {HalProtocol.Address}")).ConfigureAwait(false);
            else if (await seat.Take(d).ConfigureAwait(false) is { } taken)
                using (taken.Attachment)
                    await Answer(d.Message, asker, await Act(m, taken.Attachment, taken.Ended).ConfigureAwait(false)).ConfigureAwait(false);
        }
        (await seat.Done(d).ConfigureAwait(false))?.Dispose();
    }

    async Task<(FileFaultKind? Fault, string Said)> Act(Message m, IDisposable? attachment, CancellationToken ended)
    {
        FilePath path;
        FilePath? target;
        try { (path, target) = Places(m); }
        catch (ArgumentException e) { return (FileFaultKind.BadName, e.Message); }
        if (m.Subject != path.Text) return (FileFaultKind.BadName, $"the subject '{m.Subject}' is not the path '{path}'");
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.Stat:
                    return (null, await files.StatAsync(path).ConfigureAwait(false) is { } e ? new FileEntry(e.Kind == EntryKind.Folder, e.Length, e.Modified).ToJson() : "");
                case HalProtocol.Write:
                    var content = attachment as Stream ?? throw new FileFault(FileFaultKind.Other, path, "a write's content is its attachment, a stream");
                    await files.WriteWholeAsync(path, await Whole(content).ConfigureAwait(false), ended).ConfigureAwait(false);
                    break;
                case HalProtocol.Folder: await files.CreateFolderAsync(path).ConfigureAwait(false); break;
                case HalProtocol.Move: await files.MoveAsync(path, target!.Value).ConfigureAwait(false); break;
                case HalProtocol.Delete: await files.DeleteAsync(path, (m.Attrs[HalProtocol.Tree] as Value.Text)?.V == "true", ended).ConfigureAwait(false); break;
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return (null, "");
        }
        catch (FileFault f) { return (f.Kind, f.Message); }
        catch (Exception e) { return (FileFaultKind.Other, e.Message); }
    }

    /// <summary>The path an act names, and a move's target.</summary>
    static (FilePath Path, FilePath? Target) Places(Message m) =>
        (PathOf(m, HalProtocol.Path), m.Kind == HalProtocol.Move ? PathOf(m, HalProtocol.Target) : null);

    /// <summary>The places an act reaches; none where it names none, as it is then refused.</summary>
    static FilePath[] Reach(Message m)
    {
        try
        {
            var (path, target) = Places(m);
            return target is { } t ? [path, t] : [path];
        }
        catch (ArgumentException) { return []; }
    }

    /// <summary>The path an attribute names, refused unless it parses and is written in its one printed form: the form the gate read is the form acted on.</summary>
    static FilePath PathOf(Message m, string name)
    {
        var text = (m.Attrs[name] as Value.Text)?.V ?? throw new ArgumentException($"the act names no {name}");
        var path = FilePath.Parse(text);
        return path.Text == text ? path : throw new ArgumentException($"'{text}' is not written in its one printed form, '{path}'");
    }

    static async Task<ReadOnlyMemory<byte>> Whole(Stream content)
    {
        var whole = new MemoryStream();
        await content.CopyToAsync(whole).ConfigureAwait(false);
        return whole.GetBuffer().AsMemory(0, (int)whole.Length);
    }

    Task<Sent> Answer(Stored request, long asker, (FileFaultKind? Fault, string Said) answer) => seat.SendAsync(answer.Fault is { } fault
        ? new Message(HalProtocol.Fault, Boxes.Of(asker), request.Message.Subject)
        {
            ReplyTo = request.Seq, Attrs = Attrs.None.With(HalProtocol.FaultKind, fault.ToString()), Text = answer.Said.ReplaceLineEndings(" "),
        }
        : new Message(HalProtocol.Done, Boxes.Of(asker), request.Message.Subject) { ReplyTo = request.Seq, Body = answer.Said });
}
