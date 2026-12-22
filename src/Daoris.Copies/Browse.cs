using System.Security.Cryptography;
using Daoris.Hal.Protocol;

namespace Daoris.Copies;

public sealed partial class CopiesService
{
    // No holder transfer, save or index. The same single reader serializes the read with returns.
    async Task<CopyPage> BrowseAsync(BrowseRequest ask, CancellationToken ct)
    {
        var read = ask.Read;
        if (read.Offset < 0 || !CopyFiles.Relative(programs, read.Path)) return new("invalid");
        Occupant? held = null;
        if (ask.Lease is { } id)
        {
            if (!occupants.TryGetValue(id, out var item) || item.Kind != Held) return new("released");
            held = item.State;
        }
        var copy = held?.Copy;
        if (copy is null && read.Mode == "committed") return new("noReservation");
        var folder = copy?.Path ?? ask.Folder;
        using var files = await programs.OpenAsync(folder, ct);
        var changes = read.Mode is "changes" or "committed";
        async Task<string?> Checkout()
        {
            if (await files.StatAsync("") is not { Folder: true } root ||
                ask.Identity is not null && root.Identity != ask.Identity) return null;
            if (copy is null)
                return changes ? await programs.Git(folder, ct, "rev-parse", "--verify", "HEAD") : "";
            var tip = await trees.CheckoutAsync(copy, held!.Identity!, ct);
            return copy.Branch is null && tip != copy.Commit ? null : tip;
        }
        try
        {
            if (await Checkout() is not { } candidate) return new("changed");
            if (!changes)
            {
                var page = await browser.ReadAsync(files, folder, ask, candidate, ct);
                return await Checkout() == candidate ? page with { Candidate = copy is null ? null : candidate } : new("changed");
            }
            var line = ask.Destination ?? copy?.Source;
            var head = copy is not null && line is not null ? await trees.ResolveAsync(copy.Repository, line, null, ct) : null;
            // Writers start at their reservation. A detached proof starts at the candidate itself.
            var basis = copy is { Branch: null } && head is not null
                ? await programs.Git(folder, ct, "merge-base", head, candidate) : copy?.Commit ?? candidate;
            var diff = await DiffAsync(folder, basis, candidate, head, read, ct);
            if (await Checkout() != candidate || head is not null && await trees.ResolveAsync(copy!.Repository, line!, null, ct) != head)
                return new("changed");
            return diff with { Base = basis, Candidate = candidate, Head = head, Destination = line };
        }
        catch (InvalidDataException) { return new("large"); }
        catch (HalFault e) when (e.Fault == Fault.NotFound) { return new("missing"); }
        catch (IOException e) { return new(copy is null ? "noBase" : "changed") { Reason = e.Message }; }
    }

    async Task<CopyPage> DiffAsync(string folder, string basis, string tip, string? head, CopyRead read, CancellationToken ct)
    {
        var working = read.Mode == "changes";
        string[] revisions = working ? [basis] : [basis, tip];
        string[] flags = ["--relative", "--no-ext-diff", "--no-textconv", "--no-color", "--no-renames"];
        var key = $"{read.Mode}/{basis}/{tip}/{head}/{read.Path}";
        var untracked = false;
        List<CopyItem> paths = [];
        void Add(string path, bool added)
        {
            if (paths.Count >= 32768) throw new InvalidDataException();
            if (read.Path.Length == 0) paths.Add(new(path, false, Untracked: added));
            else if (path == read.Path) untracked = added;
        }
        if (working)
            await programs.PathsAsync(folder, ["ls-files", "-z", "--others", "--exclude-standard", "--",
                .. read.Path.Length == 0 ? Array.Empty<string>() : [read.Path]], p => Add(p, true), ct);
        if (read.Path.Length == 0)
        {
            await programs.PathsAsync(folder, ["diff", .. flags, "--name-only", "-z", .. revisions, "--"], p => Add(p, false), ct);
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
        string[] args = untracked ? ["diff", "--no-index", .. flags, "--", "/dev/null", read.Path]
            : ["diff", .. flags, .. revisions, "--", read.Path];
        await programs.PatchAsync(folder, args, Take, ct);
        var stamp = CopyFiles.Hash(key + Convert.ToHexString(hash.GetHashAndReset()));
        if (!boundary || read.Stamp is not null && read.Stamp != stamp) return new("changed");
        if (length == 0) return new("missing");
        return CopyFiles.Text(buffer.AsSpan(0, (int)Math.Min(length - read.Offset, buffer.Length)), read.Offset, stamp, diff: true);
    }
}
