using System.Collections.Immutable;
using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The one holder of the platform on the bus: it reads the `hal` seat in order and carries out its acts (`38-hal-service.md`, sections 3, 5 and 6).</summary>
public sealed class HalService
{
    readonly Seat seat;
    readonly IFiles files;
    readonly Programs programs;
    readonly int many;

    /// <summary><paramref name="many"/>, how many acts it carries out at once, is its opener's to give; below one is refused. A program is named by its
    /// path, handed to the processes in <paramref name="paths"/>' spelling.</summary>
    public HalService(Seat seat, IFiles files, IProcesses processes, IPaths paths, int many)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(many, 1);
        (this.seat, this.files, this.many, programs) = (seat, files, many, new Programs(seat, processes, paths));
    }

    /// <summary>Runs until the seat's inbox ends and the acts in flight have finished, then ends every group and program it holds, telling no end.</summary>
    public async Task RunAsync()
    {
        using var free = new SemaphoreSlim(many);
        var flight = new List<(object[] Reach, Task Finished)>();
        await free.WaitAsync().ConfigureAwait(false);
        await foreach (var d in seat.Inbox.ReadAllAsync().ConfigureAwait(false))
        {
            flight.RemoveAll(a => a.Finished.IsCompleted);
            if (Programs.EndOf(d.Message) is { } owner)
            {
                flight.Add(([], programs.Ended(owner, () => Settle(d))));   // at once, taking no place
                continue;
            }
            var reach = Reach(d.Message.Message);
            Task[] earlier = [.. flight.Where(a => a.Reach.Any(p => reach.Any(q => Overlap(p, q)))).Select(a => a.Finished)];
            flight.Add((reach, Carry(d, earlier, free)));
            await free.WaitAsync().ConfigureAwait(false);
        }
        await Task.WhenAll(flight.Select(a => a.Finished)).ConfigureAwait(false);
        await programs.Stop().ConfigureAwait(false);
    }

    async Task Carry(Delivery d, Task[] earlier, SemaphoreSlim free)
    {
        try
        {
            await Task.Yield();   // off the inbox's reader, even where a take is answered at once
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
            var onFiles = HalProtocol.FileActs.Contains(m.Kind);
            if (m.To != HalProtocol.Address || !onFiles && !HalProtocol.ProgramActs.Contains(m.Kind))
                await Answer(d.Message, asker, Reply.Failed(FileFaultKind.Other, $"Hal does {m.Kind} only when it is sent to {HalProtocol.Address}")).ConfigureAwait(false);
            else if (await seat.Take(d).ConfigureAwait(false) is { } taken)
                using (taken.Attachment)
                    await Answer(d.Message, asker, await (onFiles ? Act(m, taken.Attachment, taken.Ended) : programs.Act(taken, asker)).ConfigureAwait(false))
                        .ConfigureAwait(false);
        }
        await Settle(d).ConfigureAwait(false);
    }

    async Task Settle(Delivery d) => (await seat.Done(d).ConfigureAwait(false))?.Dispose();

    async Task<Reply> Act(Message m, IDisposable? attachment, CancellationToken ended)
    {
        FilePath path;
        FilePath? target;
        try { (path, target) = Places(m); }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        if (m.Subject != path.Text) return Reply.Failed(FileFaultKind.BadName, $"the subject '{m.Subject}' is not the path '{path}'");
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.Stat:
                    return new(null, await files.StatAsync(path).ConfigureAwait(false) is { } e ? HalProtocol.ToBody(new FileEntry(e.Kind == EntryKind.Folder, e.Length, e.Modified)) : "");
                case HalProtocol.Write:
                    var content = attachment as Stream ?? throw new FileFault(FileFaultKind.Other, path, "a write's content is its attachment, a stream");
                    await files.WriteWholeAsync(path, await Whole(content, ended).ConfigureAwait(false), ended).ConfigureAwait(false);
                    break;
                case HalProtocol.Folder: await files.CreateFolderAsync(path).ConfigureAwait(false); break;
                case HalProtocol.Move: await files.MoveAsync(path, target!.Value).ConfigureAwait(false); break;
                case HalProtocol.Delete: await files.DeleteAsync(path, (m.Attrs[HalProtocol.Tree] as Value.Text)?.V == "true", ended).ConfigureAwait(false); break;
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return new(null, "");
        }
        catch (FileFault f) { return Reply.Failed(f.Kind, f.Message); }
        catch (OperationCanceledException) when (ended.IsCancellationRequested) { return Reply.Failed(FileFaultKind.Busy, $"{m.Kind} was cut before it finished: safe to send again"); }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    static (FilePath Path, FilePath? Target) Places(Message m) =>
        (PathOf(m, HalProtocol.Path), m.Kind == HalProtocol.Move ? PathOf(m, HalProtocol.Target) : null);

    /// <summary>The places an act reaches: its paths, or the name of the group or tree it reaches; none where it names none.</summary>
    static object[] Reach(Message m)
    {
        if (HalProtocol.ProgramActs.Contains(m.Kind)) return Programs.Reach(m);
        try
        {
            var (path, target) = Places(m);
            return target is { } t ? [path, t] : [path];
        }
        catch (ArgumentException) { return []; }
    }

    /// <summary>Two places overlap where one is the other or under it, a path a path's, a name a name's (`5120/5133` under `5120`); a path and a name never.</summary>
    static bool Overlap(object a, object b) => (a, b) switch
    {
        (FilePath p, FilePath q) => p.IsUnder(q) || q.IsUnder(p),
        (string m, string n) => Programs.Within(m, n) || Programs.Within(n, m),
        _ => false,
    };

    /// <summary>The path an attribute names, refused unless it parses and is written in its one printed form: the form the gate read is the form acted on.</summary>
    internal static FilePath PathOf(Message m, string name)
    {
        var text = Text(m, name) ?? throw new ArgumentException($"the act names no {name}");
        var path = FilePath.Parse(text);
        return path.Text == text ? path : throw new ArgumentException($"'{text}' is not written in its one printed form, '{path}'");
    }

    /// <summary>An attribute as the gate read it, none where absent; one of another kind is refused, the act not being what a rule read.</summary>
    internal static string? Text(Message m, string name) => m.Attrs[name] switch { null => null, Value.Text t => t.V, _ => throw new ArgumentException($"{name} is a text") };

    internal static double? Number(Message m, string name) => m.Attrs[name] switch { null => null, Value.Number n => n.V, _ => throw new ArgumentException($"{name} is a number") };

    internal static ImmutableArray<string> Texts(Message m, string name) =>
        m.Attrs[name] switch { null => [], Value.Texts l => l.V, _ => throw new ArgumentException($"{name} is a list of texts") };

    static async Task<ReadOnlyMemory<byte>> Whole(Stream content, CancellationToken ended)
    {
        var whole = new MemoryStream();
        await content.CopyToAsync(whole, ended).ConfigureAwait(false);
        return whole.GetBuffer().AsMemory(0, (int)whole.Length);
    }

    /// <summary>Replies to the asker, then tells the act whether the reply was delivered; a send that throws is told as not delivered.</summary>
    async Task Answer(Stored request, long asker, Reply reply)
    {
        var to = Boxes.Of(asker);
        var delivered = false;
        try
        {
            delivered = (await seat.SendAsync(reply.Fault is { } fault
                ? new Message(HalProtocol.Fault, to, request.Message.Subject)
                {
                    ReplyTo = request.Seq, Attrs = Attrs.None.With(HalProtocol.FaultKind, fault), Text = reply.Said.ReplaceLineEndings(" "),
                }
                : new Message(HalProtocol.Done, to, request.Message.Subject) { ReplyTo = request.Seq, Body = reply.Said }, reply.Beside).ConfigureAwait(false))
                .Verdict == Verdict.Delivered;
        }
        finally
        {
            if (reply.After is { } after) await after(delivered).ConfigureAwait(false);
        }
    }
}

/// <summary>An act's answer: done, its body and what goes beside it, or a fault's kind and why; and what the act does once its reply was sent, given
/// whether it was delivered.</summary>
sealed record Reply(string? Fault, string Said, IDisposable? Beside = null, Func<bool, Task>? After = null)
{
    public static Reply Failed(Enum kind, string why) => new(kind.ToString(), why);
}
