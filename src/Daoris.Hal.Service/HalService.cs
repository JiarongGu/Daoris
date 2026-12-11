using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Hal.Service;

/// <summary>The one holder of the platform on the bus (design 58). It reads the `hal` seat in order, one act at a time: a request of a known kind
/// sent to `hal` it takes, acts on from the subject and attributes the gate read (handing the platform the take's token where it takes one), answers
/// to its asker and settles; any other request it answers Other; anything else it settles. What a take or a settling gives it is its own to dispose.</summary>
public sealed class HalService(Seat seat, IFiles files)
{
    /// <summary>Runs until the seat's inbox ends.</summary>
    public async Task RunAsync()
    {
        await foreach (var d in seat.Inbox.ReadAllAsync().ConfigureAwait(false))
            try { await Serve(d).ConfigureAwait(false); }
            catch (Exception) { }   // one delivery's failure (a commit refused, an attachment failing as it closes) is its own; the next goes on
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
        try { (path, target) = (PathOf(m, HalProtocol.Path), m.Kind == HalProtocol.Move ? PathOf(m, HalProtocol.Target) : null); }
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
                case HalProtocol.Delete: await files.DeleteAsync(path).ConfigureAwait(false); break;
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return (null, "");
        }
        catch (FileFault f) { return (f.Kind, f.Message); }
        catch (Exception e) { return (FileFaultKind.Other, e.Message); }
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
