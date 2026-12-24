using Daoris.Hal.Git;
using Daoris.Hal.Wsl;

namespace Daoris.Hal.Windows;

public sealed class WindowsPlatform : IPlatform
{
    readonly SystemProcesses processes = new();

    public IPaths Paths { get; } = new WindowsPaths(folder => WslSites.Served(FilePath.Parse(folder), WslSites.Registered)?.Site.Id);
    public IFiles Files { get; }
    public IProcesses Processes { get; }
    public ILoad Load { get; } = new SystemLoad();
    public IRepositories Repositories { get; }

    public WindowsPlatform()
    {
        // Watches run at the same sites as programs and use the same reading and cleanup.
        Processes = WithSites(processes, TimeProvider.System);
        Files = new SystemFiles(TimeProvider.System, Processes);
        Repositories = new GitRepositories(Paths);
    }

    internal static WslProcesses WithSites(SystemProcesses windows, TimeProvider clock) =>
        new(windows, new(windows.Start, clock, WslSites.Program, WslSites.Registered, MappedDrives.List), clock);

    public int? Enter(IReadOnlyList<string> arguments) => processes.Enter(arguments);

    // What Windows gives every program and a tool counts on: a shell finds no program by name without PATHEXT, and a temporary file goes to the folder of
    // Windows without TEMP. Then what a program reaches the network with, as a distribution's are kept (WslSites.Reading). Everything else the host
    // was started with can hold a token, and stays out.
    static readonly string[] Names =
    [
        "PATH", "PATHEXT", "ComSpec", "windir", "SystemDrive", "TEMP", "TMP", "OS", "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS",
        "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "HOME", "APPDATA", "LOCALAPPDATA", "USERNAME", "USERDOMAIN", "COMPUTERNAME", "PUBLIC",
        "ProgramData", "ALLUSERSPROFILE", "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432",
        "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "SSL_CERT_FILE", "SSL_CERT_DIR", "NODE_EXTRA_CA_CERTS",
    ];

    /// <summary>Read anew each time. An installer changes the search path Windows keeps, and this process still has the one it was started with.</summary>
    public IReadOnlyDictionary<string, string> ProgramEnvironment
    {
        get
        {
            var read = Names.Select(name => (name, value: Environment.GetEnvironmentVariable(name)))
                .Where(v => v.value is not null).ToDictionary(v => v.name, v => v.value!, StringComparer.OrdinalIgnoreCase);
            string? Kept(EnvironmentVariableTarget of)
            {
                try { return Environment.GetEnvironmentVariable("PATH", of); }
                catch (System.Security.SecurityException) { return null; }
            }
            var usual = Usual.Where(folder => read.ContainsKey(folder.In)).Select(folder => Path.Combine(read[folder.In], folder.Inside));
            if (SearchPath(read.GetValueOrDefault("PATH"), [Kept(EnvironmentVariableTarget.Machine), Kept(EnvironmentVariableTarget.User)], usual, Directory.Exists) is { } path)
                read["PATH"] = path;
            return read;
        }
    }

    // Where a maker's own installer, npm and WinGet put a program for one person. Not each of them adds its folder to the search path.
    static readonly (string In, string Inside)[] Usual =
        [("USERPROFILE", @".local\bin"), ("APPDATA", "npm"), ("LOCALAPPDATA", @"Microsoft\WinGet\Links")];

    /// <summary>What this process was started with as it stands, then each folder the kept paths name and each usual one that exists, once.</summary>
    internal static string? SearchPath(string? started, IEnumerable<string?> kept, IEnumerable<string> usual, Func<string, bool> exists)
    {
        static string Bare(string folder) => folder.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');
        static IEnumerable<string> Folders(string? path) => (path ?? "").Split(';').Where(folder => Bare(folder).Length > 0);
        var seen = Folders(started).Select(Bare).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] added = [.. kept.SelectMany(Folders).Concat(usual.Where(exists)).Where(folder => seen.Add(Bare(folder)))];
        return added.Length == 0 ? started : string.Join(';', added.Prepend(started?.TrimEnd(';')).Where(folder => !string.IsNullOrEmpty(folder)));
    }

    public FilePath ResolveHome(string? folder)
    {
        var path = (folder ?? Environment.GetEnvironmentVariable("DAORIS_HOME")) is { Length: > 0 } set ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris-Rebuild");
        return Paths.FromSystem(Path.GetFullPath(path));
    }
}
