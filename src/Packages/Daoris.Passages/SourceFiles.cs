using Daoris.Hal.Protocol;

namespace Daoris.Passages;

/// <summary>What tells a file from another at its place, or from itself after a change, without reading it. A program can put its length and its modified time back
/// after an edit; <paramref name="Changed"/> is the system's own.</summary>
public readonly record struct FileVersion(string? Identity, long Length, DateTimeOffset Modified, DateTimeOffset? Changed)
{
    public static FileVersion Of(FileEntry entry) => new(entry.Identity, entry.Length, entry.Modified, entry.Changed);
}

/// <summary>Files on a caller's lease, each read whole once for each version of it. After that a part costs that part. The caller judges which file may be read
/// and holds the lease. Nothing here opens a path of its own. What is known of the files takes at most <paramref name="most"/> bytes of memory: 16 MiB is ten
/// thousand files and more.</summary>
public sealed class SourceFiles(TimeProvider clock, long most = 16 << 20)
{
    // So much a network gives in a second, about. It weighs a wait against reading again and decides nothing else.
    const long Network = 100_000_000;

    readonly Readings readings = new(most);

    /// <summary>The file at this path as it is now, or none where it changed while it was read. <paramref name="recorded"/> is the content's name on record,
    /// in whose format this one is named. Take the parts and then ask <see cref="SourceFile.HoldsAsync"/>.</summary>
    public async Task<SourceFile?> OpenAsync(ILease files, string path, FileEntry entry, string? recorded = null, CancellationToken ct = default)
    {
        var reading = await ReadingAsync(files, path, entry, recorded?.Length == 64 ? 64 : 40).ConfigureAwait(false);
        return await WholeAsync(entry, ct).ConfigureAwait(false) is { } index ? new(index, () => files.OpenReadAsync(path), async until =>
            await files.StatAsync(path).ConfigureAwait(false) is { Folder: false, Link: false } now && FileVersion.Of(now) == reading.Version
            && (await WholeAsync(now, until).ConfigureAwait(false))?.Id == index.Id) : null;

        async Task<TextIndex?> WholeAsync(FileEntry told, CancellationToken until)
        {
            until.ThrowIfCancellationRequested();
            if (reading.Index is { } kept) return kept;
            await reading.Turn.WaitAsync(until).ConfigureAwait(false);
            try
            {
                if (reading.Index is { } meanwhile) return meanwhile;
                var rest = Rest(told, reading.Seen);
                // One that does not stand is mostly followed by two more. Of a long file they take longer than the wait.
                if (rest > TimeSpan.Zero && rest.TotalSeconds * Network <= 2.0 * told.Length)
                {
                    await Task.Delay(rest, clock, until).ConfigureAwait(false);
                    rest = TimeSpan.Zero;
                }
                var file = await files.OpenReadAsync(path).ConfigureAwait(false);
                await using var closing = file.ConfigureAwait(false);
                var index = await TextIndex.ReadAsync(file, told.Length, reading.Key.Digits, until).ConfigureAwait(false);
                if (index is not null && rest <= TimeSpan.Zero) readings.Keep(reading, index);
                return index;
            }
            finally { reading.Turn.Release(); }
        }
    }

    /// <summary>Waits until every later write has to give the file another version than this <paramref name="entry"/>. Whoever takes a file in parts and never reads
    /// the whole asks for this before each part, and holds the parts together by <see cref="FileVersion"/>. Where a system tells no change time there is nothing to
    /// wait for.</summary>
    public async Task SettleAsync(ILease files, string path, FileEntry entry, CancellationToken ct = default)
    {
        var rest = Rest(entry, (await ReadingAsync(files, path, entry, 40).ConfigureAwait(false)).Seen);
        if (entry.Changed is not null && rest > TimeSpan.Zero) await Task.Delay(rest, clock, ct).ConfigureAwait(false);
    }

    async Task<Reading> ReadingAsync(ILease files, string path, FileEntry entry, int digits)
    {
        var (version, seen) = (FileVersion.Of(entry), clock.GetTimestamp());
        // Some systems give a file no identity of its own, and its folder one. With neither, two places cannot be told apart.
        var name = entry.Identity ?? ((await files.StatAsync("").ConfigureAwait(false))?.Identity is { } folder ? $"{folder}/{path}" : null);
        return name is null ? new(("", digits), version, seen) : readings.Of((name, digits), version, seen);
    }

    // Two writes within one tick of a system's clock carry one change time, so a reading stands for a version only where it began after that tick. Either tells that it
    // is over: the clock that gave the time, where the stat has it, or as long a time since this process first saw the version. The clock here is never held against a
    // time another system gave, for the two can be any time apart. Where a system tells no change time, no reading stands.
    TimeSpan Rest(FileEntry told, long seen)
    {
        if (told.Changed is not { } changed) return TimeSpan.MaxValue;
        // Windows and Linux tick at least every 16 ms. A volume that keeps whole seconds shows it in the time itself.
        var tick = changed.UtcTicks % TimeSpan.TicksPerSecond == 0 ? TimeSpan.FromSeconds(2) : TimeSpan.FromMilliseconds(100);
        var watched = clock.GetElapsedTime(seen);
        return tick - (told.Now - changed is { } since && since > watched ? since : watched);
    }
}

/// <summary>One version of a file.</summary>
public sealed class SourceFile(TextIndex index, Func<ValueTask<Stream>> open, Func<CancellationToken, Task<bool>> holds) : SourceText(index, open)
{
    /// <summary>Whether the file is still what was opened. Every part taken before this says yes is of that one version.</summary>
    public Task<bool> HoldsAsync(CancellationToken ct = default) => holds(ct);
}
