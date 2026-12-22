using System.Globalization;
using System.Text;

namespace Daoris.Hal.Windows;

public sealed class WindowsPlatform : IPlatform
{
    public IPaths Paths { get; } = new WindowsPaths();
    public IFiles Files { get; init; } = new SystemFiles();
    public IProcesses Processes { get; init; } = new SystemProcesses();
    public ILoad Load { get; init; } = new SystemLoad();

    static readonly string[] Names =
        ["PATH", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "ProgramData", "ProgramFiles", "ProgramFiles(x86)", "HOME"];

    public IReadOnlyDictionary<string, string> ProgramEnvironment => Names.Select(name => (name, value: Environment.GetEnvironmentVariable(name)))
        .Where(v => v.value is not null).ToDictionary(v => v.name, v => v.value!, StringComparer.OrdinalIgnoreCase);

    public FilePath ResolveHome(string? folder)
    {
        var path = (folder ?? Environment.GetEnvironmentVariable("DAORIS_HOME")) is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris-Rebuild");
        return Paths.FromSystem(Path.GetFullPath(path));
    }

    public string FolderKey(FilePath folder) => Paths.ToSystem(folder).ToUpperInvariant();

    public IDisposable Hold(FilePath file)
    {
        var path = Paths.ToSystem(file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        FileStream held;
        try { held = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read); }
        catch (IOException failure) when (Holder(path) is { } pid)
        {
            throw new IOException($"Another process holds this file (pid {pid}).", failure);
        }
        try
        {
            held.SetLength(0);
            held.Write(Encoding.UTF8.GetBytes(Environment.ProcessId.ToString(CultureInfo.InvariantCulture)));
            held.Flush();
            return held;
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    // Only the open file decides ownership. The number helps diagnose contention.
    static int? Holder(string path)
    {
        using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var text = new StreamReader(read);
        return int.TryParse(text.ReadToEnd(), CultureInfo.InvariantCulture, out var pid) ? pid : null;
    }
}
