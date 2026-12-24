using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    /// <summary>What one message shows a model as pictures. Past either, a picture is still in the folder for the agent to open.</summary>
    const int PictureMost = 5 << 20, PicturesMost = 20 << 20;

    internal static IReadOnlyList<KeptFile>? FilesOf(Message m) => KeptFile.Of(m) is { Count: > 0 } files ? files : null;

    /// <summary>Words as their agent takes them, with every file it was given so far in its own folder, at the place the words name (note 103). Each is
    /// looked at once in a life, so a session started again, or moved to another maker, finds them all there as they were given. A file that cannot be
    /// put there never holds up the turn. The agent is told which and why.</summary>
    async Task<Entry> WithFilesAsync(string id, Life life, Entry entry, CancellationToken ct)
    {
        var session = Table()[id];
        var files = session.Entries.Where(e => e.N != entry.N && !session.Waiting.Contains(e.N) && !session.TakenBack.Contains(e.N)).Append(entry)
            .SelectMany(e => e.Files ?? []).SelectMany(Copies).Concat(Originals(session)).DistinctBy(f => f.Path).Where(f => !life.Placed.Contains(f.Path)).ToArray();
        var pictures = (entry.Files ?? []).Where(f => (f.Shown ?? f.Type) is not null).ToArray();
        if (files.Length == 0 && pictures.Length == 0) return entry;
        var failed = "";
        var shown = new List<Image>();
        try
        {
            using var kept = await HoldAsync(home, false).ConfigureAwait(false);
            if (files.Length > 0)
            {
                using var folder = await HoldAsync(session.Folder, true).ConfigureAwait(false);
                if (await folder.StatAsync("").ConfigureAwait(false) is not { Folder: true }) throw new IOException("the folder is gone.");
                if (await folder.StatAsync(KeptFile.Placed).ConfigureAwait(false) is { Link: true }) throw new IOException($"{KeptFile.Placed} there is a link.");
                await folder.CreateFolderAsync(KeptFile.Placed).ConfigureAwait(false);
                // No version control takes these up: they are Daoris's copies, not the project's files.
                if (await folder.StatAsync($"{KeptFile.Placed}/.gitignore").ConfigureAwait(false) is null)
                    await folder.WriteWholeAsync($"{KeptFile.Placed}/.gitignore", "*\n"u8.ToArray(), ct).ConfigureAwait(false);
                foreach (var file in files)
                    try
                    {
                        await PlaceAsync(folder, file.Path, file.Text is { } text ? Encoding.UTF8.GetBytes(text)
                            : await kept.ReadAsync(file.Path, ct).ConfigureAwait(false) ?? throw new IOException("Daoris no longer has it."), ct).ConfigureAwait(false);
                        life.Placed.Add(file.Path);
                    }
                    catch (Exception fault) when (fault is HalFault or IOException or ArgumentException) { Tell(file, fault); }
            }
            long size = 0;
            foreach (var file in pictures)
            {
                var path = file.Shown ?? file.Path;
                if (!life.Placed.Contains(path) || await kept.StatAsync(path).ConfigureAwait(false) is not { Length: <= PictureMost } there
                    || size + there.Length > PicturesMost) continue;
                if (await kept.ReadAsync(path, ct).ConfigureAwait(false) is not { } bytes || KeptFile.Picture(bytes) is not { } type) continue;
                size += bytes.Length;
                shown.Add(new(file.Name, type, $"{session.Folder}/{KeptFile.PlaceOf(path)}", bytes));
            }
        }
        catch (Exception fault) when (fault is HalFault or IOException or ArgumentException)
        {
            foreach (var file in files.Where(f => !life.Placed.Contains(f.Path))) Tell(file, fault);
        }
        return entry with { Text = entry.Text + failed, Images = shown.Count > 0 ? shown : null };

        void Tell((string Path, string Name, string? Text) file, Exception fault) => failed += $"\n[{file.Name} could not be put in your folder] {fault.Message}";

        // The same original can come back with an additional rendering. Track each path independently.
        static IEnumerable<(string Path, string Name, string? Text)> Copies(KeptFile file)
        {
            yield return (file.Path, file.Name, null);
            if (file.Shown is { } image) yield return (image, $"Preview of {file.Name}", null);
            if (file.Reading is { } text) yield return (text, $"Extracted text of {file.Name}", null);
        }

        // All of what the program was opened with cut short. One that went on from its mark has it from its maker, or in the files placed before.
        IEnumerable<(string Path, string Name, string? Text)> Originals(Session session) => session.Runs.LastOrDefault() is { How: not Opening.Warm } run
            ? (session.Line with { Delivered = [.. run.Window.SelectMany(span => span.Numbers())] }).ToPlace(life.Current?.ReadsSources == true).Select(o => (o.Path, o.Place, o.Text)) : [];

        async Task<ILease> HoldAsync(string folder, bool write) =>
            (await writes.RetryAsync(() => new HalClient(handle).OpenLeaseAsync(folder, writes.Deadline, write, ct), ct).ConfigureAwait(false)).Required();
    }

    // An unchanged copy is left alone, since a person can have it open and some systems then refuse to replace it.
    static async Task PlaceAsync(ILease folder, string path, byte[] bytes, CancellationToken ct)
    {
        var place = KeptFile.PlaceOf(path);
        if (await folder.StatAsync(place).ConfigureAwait(false) is { Folder: false } there && there.Length == bytes.Length
            && await folder.ReadAsync(place, ct).ConfigureAwait(false) is { } was && was.AsSpan().SequenceEqual(bytes)) return;
        await folder.CreateFolderAsync(place[..place.LastIndexOf('/')]).ConfigureAwait(false);
        await folder.WriteWholeAsync(place, bytes, ct).ConfigureAwait(false);
    }
}
