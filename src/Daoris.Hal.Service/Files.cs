using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>The acts on the platform's files, each on the path the gate read (`38-hal-service.md`, section 3).</summary>
sealed class Files(IFiles files)
{
    public static object[] Reach(Message m)
    {
        try
        {
            var (path, target) = Places(m);
            return target is { } t ? [path, t] : [path];
        }
        catch (ArgumentException) { return []; }
    }

    public async Task<Reply> Act(Taken taken)
    {
        var (m, ended) = (taken.Request.Message, taken.Ended);
        FilePath path;
        FilePath? target;
        bool recursive;
        try { ((path, target), recursive) = (Places(m), m.Kind == HalProtocol.Delete && Text(m, HalProtocol.Recursive) == "true"); }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        if (m.Subject != path.Text) return Reply.Failed(FileFaultKind.BadName, $"the subject '{m.Subject}' is not the path '{path}'");
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.Stat:
                    return new(null, await files.StatAsync(path).ConfigureAwait(false) is { } e ? HalProtocol.ToBody(new FileEntry(e.Kind == EntryKind.Folder, e.Length, e.Modified)) : "");
                case HalProtocol.Write:
                    var content = taken.Attachment as Stream ?? throw new FileFault(FileFaultKind.Other, path, "a write's content is its attachment, a stream");
                    await files.WriteWholeAsync(path, await Whole(content, ended).ConfigureAwait(false), ended).ConfigureAwait(false);
                    break;
                case HalProtocol.Folder: await files.CreateFolderAsync(path).ConfigureAwait(false); break;
                case HalProtocol.Move: await files.MoveAsync(path, target!.Value).ConfigureAwait(false); break;
                case HalProtocol.Delete: await files.DeleteAsync(path, recursive, ended).ConfigureAwait(false); break;
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return new(null, "");
        }
        catch (FileFault f) { return Reply.Failed(f.Kind, f.Message); }
        catch (OperationCanceledException) when (ended.IsCancellationRequested && m.Kind is HalProtocol.Write or HalProtocol.Delete)
        {
            return Reply.Failed(FileFaultKind.Busy, $"{m.Kind} was cut before it finished; sending it again finishes it");
        }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    static (FilePath Path, FilePath? Target) Places(Message m) =>
        (PathOf(m, HalProtocol.Path), m.Kind == HalProtocol.Move ? PathOf(m, HalProtocol.Target) : null);

    static async Task<ReadOnlyMemory<byte>> Whole(Stream content, CancellationToken ended)
    {
        var whole = new MemoryStream();
        await content.CopyToAsync(whole, ended).ConfigureAwait(false);
        return whole.GetBuffer().AsMemory(0, (int)whole.Length);
    }
}
