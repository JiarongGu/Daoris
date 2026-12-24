using System.Diagnostics;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>The acts on the platform's files, each on the path its act names (`38-hal-service.md`, section 3).</summary>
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

    public async Task<Reply> Act(Read taken)
    {
        var (m, ended) = (taken.Message.Message, taken.Ended);
        FilePath path;
        FilePath? target;
        bool recursive;
        string? identity;
        try
        {
            (path, target) = Places(m);
            recursive = m.Kind == HalProtocol.Delete && Text(m, HalProtocol.AttrNames.Recursive) == "true";
            identity = m.Kind == HalProtocol.Delete ? Text(m, HalProtocol.AttrNames.Identity) : null;
            if (identity is not null && !recursive) throw new ArgumentException("An identity requires a tree delete");
        }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        try
        {
            switch (m.Kind)
            {
                case HalProtocol.Stat:
                    return new(null, await files.StatAsync(path).ConfigureAwait(false) is { } e ? HalProtocol.ToBody(Of(e)) : "");
                case HalProtocol.Folder: await files.CreateFolderAsync(path).ConfigureAwait(false); break;
                case HalProtocol.Link: await files.LinkFolderAsync(path, target!.Value).ConfigureAwait(false); break;
                case HalProtocol.Move: await files.MoveAsync(path, target!.Value).ConfigureAwait(false); break;
                case HalProtocol.Delete: await files.DeleteAsync(path, recursive, ended, identity).ConfigureAwait(false); break;
                default: throw new UnreachableException($"{m.Kind} passed the service's kinds");
            }
            return new(null, "");
        }
        catch (FileFault f) { return Reply.Failed(f.Kind, f.Message); }
        catch (OperationCanceledException) when (ended.IsCancellationRequested)
        {
            return Reply.Failed(FileFaultKind.Busy, $"{m.Kind} was cut before it finished; sending it again finishes it");
        }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    /// <summary>An entry as the protocol carries it.</summary>
    public static FileEntry Of(Entry e) => new(e.Kind == EntryKind.Folder, e.Length, e.Modified, e.Resolved?.Text, e.Link, e.Identity, e.Changed, e.Now);

    static (FilePath Path, FilePath? Target) Places(Message m) =>
        (PathOf(m, HalProtocol.AttrNames.Path), m.Kind is HalProtocol.Move or HalProtocol.Link ? PathOf(m, HalProtocol.AttrNames.Target) : null);
}
