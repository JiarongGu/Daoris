namespace Daoris.Hal.Protocol;

/// <summary>What the host hands a service for the programs it starts through Hal, laid over Hal's own environment: the search path and the folders a
/// system's tools find the person's profile and programs by, as the host itself was started with them (NuGet, and so `dotnet restore`, fails without
/// them). A program the repository or the person declares takes it whole, as in direct use; Daoris's own Git takes <see cref="Path"/> alone, so no
/// global Git configuration of the person's reaches it. Only <see cref="Names"/>, never a token. An agent's session never starts from it.</summary>
public sealed record ProgramEnvironment(IReadOnlyDictionary<string, string> Variables)
{
    /// <summary>PATH, Windows' profile and program folders, and HOME where a system names the profile by it.</summary>
    public static readonly IReadOnlyList<string> Names =
        ["PATH", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "ProgramData", "ProgramFiles", "ProgramFiles(x86)", "HOME"];

    /// <summary>The host's own values of <see cref="Names"/>; one it was started without stays out.</summary>
    public static ProgramEnvironment OfHost() => new(Names.Select(name => (name, value: Environment.GetEnvironmentVariable(name)))
        .Where(v => v.value is not null).ToDictionary(v => v.name, v => v.value!, StringComparer.OrdinalIgnoreCase));

    /// <summary>The search path alone.</summary>
    public string? Path => Variables.GetValueOrDefault("PATH");

    /// <summary>Lays these over a program's environment.</summary>
    public void Over(IDictionary<string, string> environment)
    {
        foreach (var (name, value) in Variables) environment[name] = value;
    }
}
