using System.Security.Cryptography;
using Daoris.Hal.Protocol;
using Daoris.Repositories;

namespace Daoris.Copies;

public sealed partial class CopiesService
{
    // No holder transfer, save or index. The single reader serializes a checkout's files with its return. A folder no checkout holds has
    // only its Git changes read here, and CopyClient opens its files itself.
    async Task<CopyPage> BrowseAsync(BrowseRequest ask, CancellationToken ct)
    {
        var read = ask.Read;
        if (!browser.Sound(read)) return new("invalid");
        Occupant? held = null;
        if (ask.Lease is { } id)
        {
            if (!occupants.TryGetValue(id, out var item) || item.Kind != Held) return new("released");
            held = item.State;
        }
        var copy = held?.Copy;
        var changes = read.Mode is "changes" or "committed";
        if (copy is null && read.Mode != "changes") return new(changes ? "noReservation" : "invalid");
        // Plain work has a room and no repository. What is in it opens, and there is no commit to compare it with.
        if (changes && copy is { IsRoom: true }) return new("noBase");
        var folder = copy?.Path ?? ask.Folder;
        using var files = await folders.OpenAsync(folder, ct);
        async Task<string?> Checkout()
        {
            if (await files.StatAsync("") is not { Folder: true } root ||
                ask.Identity is not null && root.Identity != ask.Identity) return null;
            if (copy is null) return await repositories.AskAsync(folder, r => r.CommitAsync("HEAD", ct), ct);
            if (copy.IsRoom) return await folders.IdentityAsync(folder, held!.Identity, ct);
            var tip = await trees.CheckoutAsync(copy, held!.Identity!, ct);
            return copy.Branch is null && tip != copy.Commit ? null : tip;
        }
        try
        {
            if (await Checkout() is not { } candidate) return new("changed");
            if (!changes)
            {
                var page = await browser.ReadAsync(files, ask, candidate, ct);
                return await Checkout() != candidate ? new("changed") : copy!.IsRoom ? page : page with { Candidate = candidate };
            }
            var line = ask.Destination ?? copy?.Source;
            var head = copy is not null && line is not null ? await repositories.ResolveAsync(copy.Repository, line, null, ct) : null;
            // Writers start at their reservation. A detached proof starts at the candidate itself.
            var basis = copy is { Branch: null } && head is not null
                ? await repositories.AskAsync(folder, r => r.MergeBaseAsync(head, candidate, ct), ct)
                    ?? throw new IOException("The destination and the candidate have no commit in common.")
                : copy?.Commit ?? candidate;
            var diff = await DiffAsync(folder, basis, candidate, head, read, ct);
            if (await Checkout() != candidate || head is not null && await repositories.ResolveAsync(copy!.Repository, line!, null, ct) != head)
                return new("changed");
            return diff with { Base = basis, Candidate = candidate, Head = head, Destination = line };
        }
        catch (InvalidDataException) { return new("large"); }
        catch (HalFault e) when (e.Fault == Fault.NotFound) { return new("missing"); }
        catch (HalFault e) when (e.Fault == Fault.BadName) { return new("invalid"); }
        catch (IOException e) { return new(copy is null ? "noBase" : "changed") { Reason = e.Message }; }
    }

    async Task<CopyPage> DiffAsync(string folder, string basis, string tip, string? head, CopyRead read, CancellationToken ct)
    {
        var working = read.Mode == "changes";
        var here = new Checkout(git, folder);
        var key = $"{read.Mode}/{basis}/{tip}/{head}/{read.Path}";
        var untracked = false;
        List<CopyItem> paths = [];
        void Add(CopyItem item)
        {
            if (paths.Count >= 32768) throw new InvalidDataException();
            if (read.Path.Length == 0) paths.Add(item);
            else if (item.Path == read.Path) untracked = item.Untracked;
        }
        void Counted((string Path, int? Added, int? Removed) change) => Add(new(change.Path, false, Added: change.Added, Removed: change.Removed));
        if (working) await here.UntrackedAsync(read.Path.Length == 0 ? null : read.Path, p => Add(new(p, false, Untracked: true)), ct);
        if (read.Path.Length == 0)
        {
            if (working) await here.ChangesAsync(basis, Counted, ct);
            else foreach (var change in await repositories.AskAsync(folder, r => r.ChangesAsync(basis, tip, true, ct), ct)) Counted(change);
            return CopyFiles.List([.. paths.OrderBy(p => p.Path, StringComparer.Ordinal)], read, key);
        }

        // Hash the bounded stream while retaining only the requested page. A same-length
        // edit in an earlier hunk must invalidate continuation even if HEAD did not move.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[CopyFiles.Size + 1];
        long length = 0;
        bool boundary = read.Offset == 0;
        void Take(ReadOnlyMemory<byte> bytes)
        {
            hash.AppendData(bytes.Span);
            if (length < read.Offset && read.Offset <= length + bytes.Length)
                boundary = bytes.Span[(int)(read.Offset - length) - 1] == '\n';
            var from = (int)Math.Clamp(read.Offset - length, 0, bytes.Length);
            var into = (int)Math.Clamp(length - read.Offset, 0, buffer.Length);
            bytes.Span.Slice(from, Math.Min(bytes.Length - from, buffer.Length - into)).CopyTo(buffer.AsSpan(into));
            length += bytes.Length;
        }
        if (working) await here.PatchAsync(basis, read.Path, untracked, Take, ct);
        else if (await repositories.AskAsync(folder, r => r.PatchAsync(basis, tip, read.Path, ct), ct) is { Length: > 0 } patch) Take(patch);
        var stamp = CopyFiles.Hash(key + Convert.ToHexString(hash.GetHashAndReset()));
        if (!boundary || read.Stamp is not null && read.Stamp != stamp) return new("changed");
        if (length == 0) return new("missing");
        return CopyFiles.Diff(buffer.AsSpan(0, (int)Math.Min(length - read.Offset, buffer.Length)), read.Offset, stamp);
    }
}
