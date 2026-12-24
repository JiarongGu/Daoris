namespace Daoris.Configuration;

/// <summary>What the record calls the settings in force. Each of these facts carries every registered repository, under `repositories`.</summary>
public static class ConfigurationProtocol
{
    public const string Loaded = "config.loaded@1", Changed = "config.changed@1";
}

/// <summary>A registered repository: its main checkout's folder, the line it is followed on and its workspace, or none for the unnamed one.</summary>
public sealed record Repository(string Name, string Folder, string Line, string? Workspace)
{
    public bool At(string folder, StringComparer folders) => folders.Equals(Folder.TrimEnd('/'), folder.TrimEnd('/'));
}
