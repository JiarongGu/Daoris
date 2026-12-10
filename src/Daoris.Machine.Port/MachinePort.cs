using Daoris.Hal;
using Daoris.Kernel;

namespace Daoris.Machine.Port;

/// <summary>The one holder of the platform on the bus (design 58). It reads the `machine` seat in order, one act at a time: a request of a known kind
/// sent to `machine` it takes, acts on from the subject and attributes the gate read, answers to its asker and settles; any other request it answers
/// Other; anything else it settles.</summary>
public sealed class MachinePort(Seat seat, IFiles files)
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
        using var attachment = d.Attachment;
        var m = d.Message.Message;
        if (m.Request && d.Message.From is { } asker)
        {
            if (m.To != MachineKinds.Address || !MachineKinds.Acts.Contains(m.Kind))
                await Answer(d.Message, asker, (FileFaultKind.Other, $"the machine does {m.Kind} only when it is sent to {MachineKinds.Address}")).ConfigureAwait(false);
            else if ((await seat.Begin(d).ConfigureAwait(false)).Verdict == Verdict.Delivered)
                await Answer(d.Message, asker, await Act(m, attachment).ConfigureAwait(false)).ConfigureAwait(false);
        }
        await seat.Done(d).ConfigureAwait(false);
    }

    async Task<(FileFaultKind? Fault, string Said)> Act(Message m, IDisposable? attachment)
    {
        FilePath path;
        FilePath? target;
        try { (path, target) = (PathOf(m, MachineKinds.Path), m.Kind == MachineKinds.Move ? PathOf(m, MachineKinds.Target) : null); }
        catch (ArgumentException e) { return (FileFaultKind.BadName, e.Message); }
        if (m.Subject != path.Text) return (FileFaultKind.BadName, $"the subject '{m.Subject}' is not the path '{path}'");
        try
        {
            switch (m.Kind)
            {
                case MachineKinds.Stat:
                    return (null, await files.StatAsync(path).ConfigureAwait(false) is { } e ? new FileEntry(e.Kind == EntryKind.Folder, e.Length, e.Modified).ToJson() : "");
                case MachineKinds.Write:
                    var content = attachment as Stream ?? throw new FileFault(FileFaultKind.Other, path, "a write's content is its attachment, a stream");
                    await files.WriteWholeAsync(path, await Whole(content).ConfigureAwait(false)).ConfigureAwait(false);
                    break;
                case MachineKinds.Folder: await files.CreateFolderAsync(path).ConfigureAwait(false); break;
                case MachineKinds.Move: await files.MoveAsync(path, target!.Value).ConfigureAwait(false); break;
                case MachineKinds.Delete: await files.DeleteAsync(path).ConfigureAwait(false); break;
                default: return (FileFaultKind.Other, $"the machine does no {m.Kind}");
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

    Task<Sent> Answer(Stored request, long asker, (FileFaultKind? Fault, string Said) answer)
    {
        var call = request.Message.Attrs[MachineKinds.Call] is Value.Text named ? Attrs.None.With(MachineKinds.Call, named.V) : Attrs.None;
        return seat.SendAsync(answer.Fault is { } fault
            ? new Message(MachineKinds.Fault, Boxes.Of(asker), request.Message.Subject)
            {
                ReplyTo = request.Seq, Attrs = call.With("fault", fault.ToString()), Text = answer.Said.ReplaceLineEndings(" "),
            }
            : new Message(MachineKinds.Done, Boxes.Of(asker), request.Message.Subject) { ReplyTo = request.Seq, Attrs = call, Body = answer.Said });
    }
}
