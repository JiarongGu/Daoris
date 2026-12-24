using System.Text;
using System.Threading.Channels;

namespace Daoris.Hal.Wsl;

public sealed partial class WslSites
{
    /// <summary>The distribution that serves a folder under one of its two server names, and the folder's place there; none for any other folder.</summary>
    public static (Site Site, FilePath There)? Served(FilePath folder, Func<IReadOnlyList<Site>> registered)
    {
        if (!folder.Text.StartsWith("//", StringComparison.Ordinal)) return null;
        var parts = folder.Text[2..].Split('/', 3);
        if (!parts[0].Equals("wsl.localhost", StringComparison.OrdinalIgnoreCase) && !parts[0].Equals("wsl$", StringComparison.OrdinalIgnoreCase)) return null;
        if (registered().FirstOrDefault(site => site.Name.Equals(parts[1], StringComparison.OrdinalIgnoreCase)) is not { } found) return null;
        return (found, FilePath.Parse("/" + Mounts.Linux(parts.Length == 3 ? parts[2] : "")));
    }

    /// <summary>Watches a folder of a distribution's own files. Windows refuses to watch those, so <see cref="Watcher"/> asks the kernel that keeps them,
    /// as a program started there. The watch is given at once: the distribution may be starting, or not answering at all. No change is missed once it is
    /// <see cref="IWatch.Ready"/>, and what cannot be watched, or was not within a minute, ends it with the reason.</summary>
    public static IWatch Watch(Func<StartSpec, StartResult> start, Site site, FilePath there, FilePath folder, int most, TimeProvider clock)
    {
        var watch = new Watching(folder, most);
        var started = start(new("python3", ["-I", "-S", "-c", Watcher, there.Text], Tools, FilePath.Parse("/")) { Site = site.Id });
        if (started is not StartResult.Started { Tree: var tree }) throw new FileFault(FileFaultKind.Other, folder, ((StartResult.NotStarted)started).Detail);
        return new Guest(watch, tree, site.Name, folder, clock);
    }

    /// <summary>The program that watches, read into the watch. Its input is what holds it: it ends when that closes, however Daoris came to close it.</summary>
    sealed class Guest : IWatch, IDisposable
    {
        const int NoProgram = 127;   // what a shell that found no program ends with
        static readonly TimeSpan Leaving = TimeSpan.FromSeconds(2);

        readonly TaskCompletionSource<FileFault?> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly Watching watch;
        readonly ITree tree;
        readonly string distribution;
        readonly FilePath folder;
        readonly TimeProvider clock;
        Task ending = Task.CompletedTask;

        public Guest(Watching watch, ITree tree, string distribution, FilePath folder, TimeProvider clock)
        {
            (this.watch, this.tree, this.distribution, this.folder, this.clock) = (watch, tree, distribution, folder, clock);
            watch.Hold(this);
            Ready = OpenAsync();
            _ = Task.Run(ReadAsync);
        }

        public Task Ready { get; }

        public ChannelReader<Change> Changes => watch.Changes;

        /// <summary>The watch calls it once, whichever way it ends, before it tells that end.</summary>
        void IDisposable.Dispose() => ending = Task.Run(LeaveAsync);

        public async ValueTask DisposeAsync()
        {
            await watch.DisposeAsync().ConfigureAwait(false);
            await ending.ConfigureAwait(false);
        }

        // It leaves by itself. One that does not is ended as any start in a distribution is.
        async Task LeaveAsync()
        {
            try
            {
                await tree.Input.DisposeAsync().ConfigureAwait(false);
                await tree.Exited.WaitAsync(Leaving, clock).ConfigureAwait(false);
            }
            catch (Exception e) when (e is TimeoutException or IOException) { }
            await tree.DisposeAsync().ConfigureAwait(false);
        }

        async Task OpenAsync()
        {
            try { await ready.Task.WaitAsync(Opening, clock).ConfigureAwait(false); }
            catch (TimeoutException) { End(new(FileFaultKind.Other, folder, $"'{distribution}' did not watch '{folder}' within {Opening.TotalSeconds:0} seconds")); }
            if (await ready.Task.ConfigureAwait(false) is { } refused) throw refused;
        }

        void End(FileFault why)
        {
            ready.TrySetResult(why);
            watch.End(why);
        }

        async Task ReadAsync()
        {
            try
            {
                using var error = new MemoryStream();
                var complaining = tree.Error.CopyToAsync(error);
                var said = await TakeAsync().ConfigureAwait(false);
                await complaining.ConfigureAwait(false);
                var code = (await tree.Exited.ConfigureAwait(false)).Code;
                End(new(FileFaultKind.Other, folder, code == NoProgram
                    ? $"'{distribution}' has no python3, which Daoris needs there to watch its files"
                    : $"'{folder}' is not watched: " + new Said(code, Encoding.UTF8.GetBytes(said), error.ToArray()).Why($"what watched it in '{distribution}' ended")));
            }
            catch (Exception e) { End(new(FileFaultKind.Other, folder, $"'{folder}' is not watched: {e.Message}", e)); }   // no fault of a reader nobody awaits is lost
        }

        /// <summary>Takes each record, a letter and what it is about, ended by a NUL, until the output ends. Gives back what was no record: what
        /// `wsl.exe` itself says comes on the same stream.</summary>
        async Task<string> TakeAsync()
        {
            using var output = new StreamReader(tree.Output, Encoding.UTF8, detectEncodingFromByteOrderMarks: false);
            var (buffer, record, other) = (new char[4096], new StringBuilder(), new StringBuilder());
            while (await output.ReadAsync(buffer).ConfigureAwait(false) is var read and > 0)
                for (var at = 0; at < read; at++)
                    if (buffer[at] != '\0') record.Append(buffer[at]);
                    else
                    {
                        if (!Take(record.ToString())) other.Append(record);
                        record.Clear();
                    }
            return other.Append(record).ToString();
        }

        bool Take(string record)
        {
            if (record == "ready") return ready.TrySetResult(null);
            if (record.Split(' ', 2) is [['E', .. var kind], var why] && Enum.TryParse<FileFaultKind>(kind, out var fault))
            {
                End(new(fault, folder, $"'{folder}' cannot be watched: {why}"));
                return true;
            }
            if (!ready.Task.IsCompleted) return false;
            switch (record)
            {
                case "L": watch.Lose(); return true;
                case ['T', _, ..]: watch.Touched(folder / Mounts.Spelled(record[1..])); return true;
                case ['A', _, ..]: watch.Appeared(folder / Mounts.Spelled(record[1..])); return true;
                default: return false;
            }
        }
    }

    /// <summary>Watches the folder it is given and every folder below by the kernel's own events (inotify), which cover one folder each. It says
    /// `ready`, then `T` with a place to look at, `A` with a folder that appeared, `L` when changes were lost, `E` with why it ends. A folder is watched
    /// before it is listed, so what appears meanwhile is either listed or told. A folder that moved is watched afresh under its new name, since the
    /// events that wait still carry its old one.</summary>
    internal static readonly string Watcher = """
        import ctypes, errno, os, re, select, struct, sys
        MODIFY, ATTRIB, WRITTEN, LEFT, CAME, MADE, DELETED, MOVED = 0x2, 0x4, 0x8, 0x40, 0x80, 0x100, 0x200, 0x800
        LOST, IGNORED, ONLY_FOLDER, NO_FOLLOW, FOLDER = 0x4000, 0x8000, 0x1000000, 0x2000000, 0x40000000
        # What another system changes behind these mounts, this kernel is not told.
        DEAF = {b"9p", b"drvfs", b"virtiofs", b"cifs", b"smb3", b"nfs", b"nfs4", b"proc", b"sysfs"}
        libc = ctypes.CDLL(None, use_errno=True)
        fd, above = -1, -1
        place, watched, deaf, told = {}, {}, set(), {}

        def flush():
            data = b"".join(record + b"\0" for record in told)
            told.clear()
            while data:
                data = data[os.write(1, data):]

        def end(kind, why):
            told[b"E" + kind + b" " + why] = None
            flush()
            sys.exit()

        def add(path, mask):
            wd = libc.inotify_add_watch(fd, path, mask | ONLY_FOLDER)
            if wd < 0 and ctypes.get_errno() in (errno.ENOSPC, errno.ENOMEM):
                end(b"Other", b"it has more folders than fs.inotify.max_user_watches allows there")
            return wd

        def walk(top):
            todo = [top]
            while todo:
                path = todo.pop()
                if path in deaf:
                    continue
                wd = add(path, MODIFY | ATTRIB | WRITTEN | LEFT | CAME | MADE | DELETED | MOVED | NO_FOLLOW)
                if wd < 0:
                    continue    # gone since, or closed to this user
                if watched.get(place.get(wd)) == wd:
                    del watched[place[wd]]
                place[wd], watched[path] = path, wd
                try:
                    with os.scandir(path) as entries:
                        todo.extend(path + b"/" + e.name for e in entries if e.is_dir(follow_symlinks=False))
                except OSError:
                    pass

        def drop(top):
            for path in [p for p in watched if p == top or p.startswith(top + b"/")]:
                wd = watched.pop(path)
                place.pop(wd, None)
                libc.inotify_rm_watch(fd, wd)

        # The folder's own removal is told by the one above: this program is in it, and that keeps the kernel from saying so itself.
        def look_above():
            global above
            if above >= 0:
                libc.inotify_rm_watch(fd, above)
            above = add(b"..", LEFT | DELETED)

        def check():
            try:
                return os.getcwdb()
            except FileNotFoundError:
                end(b"NotFound", b"it is gone")

        def begin():
            global fd, above
            if fd >= 0:
                os.close(fd)
            fd, above = libc.inotify_init1(os.O_CLOEXEC), -1
            if fd < 0:
                end(b"Other", b"fs.inotify.max_user_instances are watching there already")
            place.clear()
            watched.clear()
            look_above()
            walk(b".")
            check()
            if b"." not in watched:
                end(b"Denied", b"it is closed to the user there")

        def take(data):
            at = 0
            while at < len(data):
                wd, mask, _, size = struct.unpack_from("iIII", data, at)
                name = data[at + 16:at + 16 + size].rstrip(b"\0")
                at += 16 + size
                if mask & LOST:
                    begin()
                    told.clear()
                    told[b"L"] = None
                    return
                folder = place.get(wd)
                if mask & IGNORED:
                    if watched.get(folder) == wd:
                        del watched[folder]
                    place.pop(wd, None)
                elif folder == b"." and mask & MOVED:
                    look_above()
                elif folder and name:
                    path = folder + b"/" + name
                    if mask & FOLDER and mask & LEFT:
                        drop(path)
                    if mask & FOLDER and (mask & (CAME | MADE) or mask & ATTRIB and path not in watched):
                        walk(path)
                        told[b"A" + path[2:]] = None
                    else:
                        told[b"T" + path[2:]] = None

        # Entered here, so that why it cannot be is told by its kind.
        try:
            os.chdir(sys.argv[1])
        except FileNotFoundError:
            end(b"NotFound", b"it is not there")
        except NotADirectoryError:
            end(b"Taken", b"it is a file")
        except OSError as refused:
            end(b"Denied", os.fsencode(refused.strerror))
        root, kind, longest = check(), b"", 0
        with open("/proc/self/mountinfo", "rb") as mounts:
            for line in mounts:
                before, after = line.split(b" - ", 1)
                mount = re.sub(rb"\\([0-7]{3})", lambda code: bytes([int(code[1], 8)]), before.split(b" ")[4])
                inside = mount.rstrip(b"/") + b"/"
                if (root + b"/").startswith(inside) and len(inside) >= longest:
                    kind, longest = after.split(b" ")[0], len(inside)
                elif after.split(b" ")[0] in DEAF and mount.startswith(root.rstrip(b"/") + b"/"):
                    deaf.add(b"." + mount[len(root.rstrip(b"/")):])
        if kind in DEAF:
            end(b"Other", b"another system keeps it (" + kind + b") and changes it without a word there; give it by its own path")
        begin()
        os.write(1, b"ready\0")
        while True:
            come = select.select([0, fd], [], [])[0]
            if 0 in come and not os.read(0, 4096):
                break
            if fd in come:
                take(os.read(fd, 65536))
                check()
                flush()
        """.ReplaceLineEndings("\n");
}
