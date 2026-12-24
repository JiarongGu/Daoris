using Xunit;

namespace Daoris.Hal.Windows.Tests;

public sealed class WindowsFoldersTests
{
    [Fact]
    public void The_home_uses_the_supplied_folder_or_the_persons_windows_setting()
    {
        var platform = new WindowsPlatform();
        Assert.Equal(FilePath.Parse("D:/x"), platform.ResolveHome(@"D:\x\"));
        var expected = Environment.GetEnvironmentVariable("DAORIS_HOME") is { Length: > 0 } folder
            ? Path.GetFullPath(folder) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daoris-Rebuild");
        Assert.Equal(platform.Paths.FromSystem(expected), platform.ResolveHome(null));
    }

    // A program installed while Daoris is open joins the search path Windows keeps for the next one it starts. This process still has the one it began with.
    [Theory]
    [InlineData(null, null, "C:/start/bin")]
    [InlineData("C:/start/bin;C:/all", "c:/START/bin/;C:/mine;;", "C:/start/bin;C:/all;C:/mine")]
    [InlineData("\"C:/start/bin\"", "C:/mine;C:/mine", "C:/start/bin;C:/mine")]
    public void The_search_path_keeps_what_Daoris_started_with_and_adds_what_windows_has_since(string? machine, string? user, string expected) =>
        Assert.Equal(expected, WindowsPlatform.SearchPath("C:/start/bin", [machine, user], [], _ => true));

    [Fact]
    public void A_folder_the_makers_install_into_is_searched_last_and_only_where_it_is_there()
    {
        Assert.Equal("C:/start;C:/new;C:/me/.local/bin", WindowsPlatform.SearchPath("C:/start", ["C:/new"], ["C:/me/.local/bin", "C:/me/npm"], folder => folder != "C:/me/npm"));
        // One already on the path keeps its place.
        Assert.Equal("C:/me/.local/bin;C:/start", WindowsPlatform.SearchPath("C:/me/.local/bin;C:/start", [], [@"C:\me\.local\bin"], _ => true));
        Assert.Null(WindowsPlatform.SearchPath(null, [null], ["C:/none"], _ => false));
    }

    [Fact]
    public void The_real_search_path_holds_every_folder_this_process_has()
    {
        var offered = new WindowsPlatform().ProgramEnvironment["PATH"];
        Assert.StartsWith(Environment.GetEnvironmentVariable("PATH")!.TrimEnd(';'), offered);
    }

    [Fact]
    public void A_tool_the_person_keeps_elsewhere_is_named_and_a_key_or_an_accounts_home_is_not()
    {
        string[] tools = ["JAVA_HOME", "DOTNET_ROOT", "GOPATH", "PNPM_HOME", "CARGO_HOME", "ANDROID_HOME"];
        string[] drivers = ["CLAUDE_CODE_GIT_BASH_PATH", "OTHER_DRIVER_TOOL"];
        string[] own = ["CLAUDE_CONFIG_DIR", "CODEX_HOME", "GROK_HOME", "ANTHROPIC_API_KEY", "NPM_TOKEN", "JAVA_TOOL_OPTIONS", "SSH_AUTH_SOCK"];
        var started = tools.Concat(own).Concat(drivers).ToDictionary(name => name, name => $"C:/{name}");
        var offered = WindowsPlatform.Offered((name, of) => of == EnvironmentVariableTarget.Process ? started.GetValueOrDefault(name) : null, _ => false);
        Assert.Equal(tools.Order(), offered.Keys.Order());
        Assert.All(tools, name => Assert.Equal(started[name], offered[name]));
        var wired = WindowsPlatform.Offered((name, of) => of == EnvironmentVariableTarget.Process ? started.GetValueOrDefault(name) : null, _ => false, WindowsPlatform.WithTools(drivers));
        Assert.Equal(tools.Concat(drivers).Order(), wired.Keys.Order());
    }

    // As with the search path: a JDK installed while Daoris is open is found by the next program, and what Daoris was started with stands.
    [Fact]
    public void What_an_installer_set_since_is_read_from_what_windows_keeps_the_persons_before_the_computers()
    {
        var kept = new Dictionary<(string, EnvironmentVariableTarget), string>
        {
            [("GOPATH", EnvironmentVariableTarget.Process)] = "C:/started", [("GOPATH", EnvironmentVariableTarget.User)] = "C:/later",
            [("JAVA_HOME", EnvironmentVariableTarget.User)] = "C:/mine", [("JAVA_HOME", EnvironmentVariableTarget.Machine)] = "C:/all",
            [("DOTNET_ROOT", EnvironmentVariableTarget.Machine)] = "C:/dotnet",
            // Windows keeps these for its own account, not for the person.
            [("USERNAME", EnvironmentVariableTarget.Machine)] = "SYSTEM", [("TEMP", EnvironmentVariableTarget.Machine)] = "C:/Windows/TEMP",
        };
        var offered = WindowsPlatform.Offered((name, of) => kept.GetValueOrDefault((name, of)), _ => false);
        Assert.Equal(["DOTNET_ROOT=C:/dotnet", "GOPATH=C:/started", "JAVA_HOME=C:/mine"], offered.Select(v => $"{v.Key}={v.Value}").Order());
    }

    // What a program the person starts finds here. The rest of what this process was given can hold a key, and stays here.
    [Fact]
    public async Task A_shell_started_with_what_the_platform_offers_finds_programs_by_name_and_the_persons_own_folders()
    {
        Environment.SetEnvironmentVariable("GARDEN_TOKEN", "secret");
        var platform = new WindowsPlatform();
        var (processes, person) = (platform.Processes, platform.ProgramEnvironment);
        Assert.DoesNotContain("GARDEN_TOKEN", person.Keys);
        var env = new Dictionary<string, string>(person, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in processes.RequiredEnvironment) env[name] = value;
        const string script = "[Console]::OutputEncoding = [Text.Encoding]::UTF8; (Get-Command icacls).Source; [IO.Path]::GetTempPath(); [Environment]::GetFolderPath('UserProfile'); $env:ComSpec";
        await using var shell = Assert.IsType<StartResult.Started>(processes.Start(new("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command", script], env,
            platform.Paths.FromSystem(Path.GetTempPath())))).Tree;
        shell.Input.Close();
        var said = await new StreamReader(shell.Output).ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal([Path.Combine(Environment.SystemDirectory, "icacls.exe"), Path.GetTempPath(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable("ComSpec")!], said.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
    }
}
