namespace Daoris.Hal.Wsl;

public sealed partial class WslSites
{
    static readonly Dictionary<string, string> Tools = new() { ["PATH"] = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin", ["LC_ALL"] = "C" };

    /// <summary>Deletes a folder of a distribution's own files with all it holds, as a program there. Its share keeps a link that leads nowhere and what lies in
    /// a folder closed to writing. No link is followed, and what is mounted below stays with the folder it is on.</summary>
    /// <param name="folder">The same folder as Windows names it, for a refusal.</param>
    /// <param name="number">Its number in the file system there, which its share tells Windows as the file's index. Another folder under the name is refused.</param>
    public static async Task DeleteAsync(Func<StartSpec, StartResult> start, Site site, FilePath there, FilePath folder, ulong number, CancellationToken ct)
    {
        if (there.Parent is not { } parent) throw new FileFault(FileFaultKind.Denied, folder, $"'{folder}' is all of '{site.Name}'");
        var started = start(new("/bin/sh", ["-c", Deleter, "daoris", there.Text, $"{number}"], Tools, parent) { Site = site.Id });
        if (started is not StartResult.Started { Tree: var tree }) throw new FileFault(FileFaultKind.Other, folder, ((StartResult.NotStarted)started).Detail);
        await using var ending = tree.ConfigureAwait(false);
        await tree.Input.DisposeAsync().ConfigureAwait(false);
        using MemoryStream output = new(), error = new();
        await Task.WhenAll(tree.Output.CopyToAsync(output, ct), tree.Error.CopyToAsync(error, ct)).ConfigureAwait(false);
        var code = (await tree.Exited.WaitAsync(ct).ConfigureAwait(false)).Code;
        if (code == Another) throw new FileFault(FileFaultKind.Taken, folder, $"Different directory at '{folder}'");
        if (code != 0) throw new FileFault(FileFaultKind.Denied, folder, $"'{folder}' is not all gone: " + new Said(code, output.ToArray(), error.ToArray()).Why($"'{site.Name}' kept some of it"));
    }

    const int Another = 3;

    /// <summary>$1 is the folder and $2 its number. Being in the folder holds it, whatever is done to its name. A second pass opens the folders that are closed to
    /// their owner. That changes no file, since one can have another name outside.</summary>
    internal static readonly string Deleter = $$"""
        cd -P -- "$1" || exit 1
        set -- "$1" "$2" $(ls -di .)
        [ "$2" = "$3" ] || exit {{Another}}
        find . -xdev -depth ! -name . -delete 2>/dev/null
        if [ -n "$(ls -A .)" ]; then
          find . -xdev -type d ! -perm -700 -exec chmod u+rwx {} \;
          find . -xdev -depth ! -name . -delete
        fi
        cd / && rmdir -- "$1"
        """.ReplaceLineEndings("\n");
}
