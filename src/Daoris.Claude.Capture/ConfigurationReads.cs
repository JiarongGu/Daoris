using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Driver.Claude;

sealed class ConfigurationReads : IAsyncDisposable
{
    readonly CancellationTokenSource closing = new();
    readonly List<Task<bool>> watches = [];
    readonly List<string> absent = [];

    [SupportedOSPlatform("windows")]
    public void Begin(string home, string work, string root, bool machine)
    {
        foreach (var path in Candidates(home, work, root, machine).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var file = CreateFileW(path, GenericRead, Everything, 0, FileMode.Open, (uint)FileOptions.Asynchronous, 0);
            if (!file.IsInvalid) watches.Add(Watch(file, closing.Token));
            else
            {
                if (Marshal.GetLastPInvokeError() is NotFound or PathNotFound) absent.Add(path);
                else watches.Add(Task.FromResult(false));
                file.Dispose();
            }
        }
    }

    static IEnumerable<string> Candidates(string home, string work, string root, bool machine)
    {
        yield return Path.Combine(home, "CLAUDE.md");
        yield return Path.Combine(home, "settings.json");
        yield return Path.Combine(home, "settings.local.json");
        for (var at = new DirectoryInfo(work); at != null; at = at.Parent)
        {
            foreach (var name in new[] { "CLAUDE.md", "CLAUDE.local.md", ".claude/CLAUDE.md", ".claude/settings.json", ".claude/settings.local.json" })
                yield return Path.Combine(at.FullName, name);
            if (!machine && at.FullName.Equals(root, StringComparison.OrdinalIgnoreCase)) break;
        }
        if (!machine) yield break;
        var managed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ClaudeCode");
        yield return Path.Combine(managed, "CLAUDE.md");
        yield return Path.Combine(managed, "managed-settings.json");
    }

    public async Task<bool> Unopened()
    {
        closing.Cancel();
        var results = await Task.WhenAll(watches).WaitAsync(TimeSpan.FromSeconds(5));
        return results.All(ok => ok) && absent.All(path => AttributesOf(path) == null);
    }

    public async ValueTask DisposeAsync()
    {
        try { if (!closing.IsCancellationRequested) await Unopened(); }
        finally { closing.Dispose(); }
    }

    // A level-one oplock breaks on a second data open. Close at once to let that open proceed.
    [SupportedOSPlatform("windows")]
    static unsafe Task<bool> Watch(SafeFileHandle file, CancellationToken stop)
    {
        const int RequestLevelOne = 0x90000, Pending = 997, Aborted = 995;
        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bound = ThreadPoolBoundHandle.BindHandle(file);
        var operation = bound.AllocateNativeOverlapped((error, _, pointer) =>
        {
            bound.FreeNativeOverlapped(pointer);
            bound.Dispose();
            lock (file) file.Dispose();
            result.TrySetResult(stop.IsCancellationRequested && error == Aborted);
        }, null, null);
        if (!DeviceIoControl(file, RequestLevelOne, 0, 0, 0, 0, 0, operation) && Marshal.GetLastPInvokeError() != Pending)
        {
            bound.FreeNativeOverlapped(operation);
            bound.Dispose();
            file.Dispose();
            result.SetResult(false);
        }
        else stop.Register(() =>
        {
            lock (file) if (!file.IsClosed) CancelIoEx(file, 0);
        });
        return result.Task;
    }

    [DllImport("kernel32.dll")]
    static extern bool CancelIoEx(SafeFileHandle file, nint operation);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern unsafe bool DeviceIoControl(SafeFileHandle file, int code, nint input, int length, nint output,
        int size, nint returned, NativeOverlapped* operation);
}
