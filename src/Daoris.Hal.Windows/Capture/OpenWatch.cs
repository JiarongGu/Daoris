using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using Daoris.Hal;
using Daoris.Hal.Windows;
using static Daoris.Hal.Windows.Native;

namespace Daoris.Captures;

static class CapturePlatform
{
    public static bool Available => OperatingSystem.IsWindows();
    public static IPlatform Open() => new WindowsPlatform();
    public static ImmutableSortedDictionary<string, string>.Builder EnvironmentFor(FilePath scratch)
    {
        var env = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in new[] { "PATH", "PATHEXT", "COMSPEC", "ProgramFiles" })
            if (Environment.GetEnvironmentVariable(key) is { } value) env[key] = value;
        foreach (var key in new[] { "HOME", "USERPROFILE", "TEMP", "TMP" }) env[key] = scratch.Text;
        return env;
    }

    public static IOpenWatch Watch(IEnumerable<string> paths) => new OpenWatch(paths);
}

/// <summary>The capture tool's watch on Windows: a level-one oplock on each file that is there, and absence kept for each that is not.</summary>
sealed class OpenWatch : IOpenWatch
{
    readonly CancellationTokenSource closing = new();
    readonly List<Task<bool>> watches = [];
    readonly List<string> absent = [];

    public OpenWatch(IEnumerable<string> paths)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The open watch holds Windows oplocks.");
        foreach (var path in paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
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
