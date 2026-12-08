using System.ComponentModel;
using System.Diagnostics;

namespace Daoris.Kernel;

/// <summary>Whether a process another host or an earlier life recorded still runs: a pid and its start time, since a pid alone can be another process's by now.
/// The record locks (<see cref="FileStore"/>) and the process records read it.</summary>
public static class ProcessLiveness
{
    static readonly TimeSpan SameStart = TimeSpan.FromSeconds(2);

    /// <summary>Whether the process with this pid, started at <paramref name="start"/>, still runs: a pid reused by a later process is not it.</summary>
    public static bool IsRunning(int pid, DateTimeOffset start, bool whenUnreadable = false)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return (new DateTimeOffset(process.StartTime) - start).Duration() <= SameStart && !process.HasExited;
        }
        catch (Win32Exception) { return whenUnreadable; }   // its start cannot be read (access denied): a caller that must not take what a live one holds says it lives
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    /// <summary>When the process with this pid started; null where it cannot be read.</summary>
    public static DateTimeOffset? StartOf(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return new DateTimeOffset(process.StartTime); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
    }
}
