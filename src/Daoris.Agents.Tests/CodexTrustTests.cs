using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>A Codex account home marks the folder a start runs in as a trusted project, so Codex does not refuse it (the file's other bytes stay).</summary>
public class CodexTrustTests : IDisposable
{
    readonly Scratch dir = new();

    public void Dispose() => dir.Dispose();

    string Home => dir.Sub("home");
    string Config => Path.Combine(Home, "config.toml");

    static string Header(string folder) => "[projects.\"" + Path.GetFullPath(folder).Replace("\\", "\\\\") + "\"]";

    void Start(string folder, string agent = "codex-acp") =>
        LaunchEnvironment.Prepare(AgentAdapter.For(new AgentId(agent))!, new LaunchInput(Home, folder, new Dictionary<string, string>()));

    static int Count(string text, string part) => text.Split(part).Length - 1;

    [Fact]
    public void A_missing_config_gains_the_folder_as_a_trusted_project()
    {
        var folder = dir.Sub("work");
        Start(folder);
        Assert.Equal(Header(folder) + "\ntrust_level = \"trusted\"\n", File.ReadAllText(Config).Replace("\r\n", "\n"));
    }

    [Fact]
    public void An_empty_config_gains_the_table()
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(Config, "");
        var folder = dir.Sub("work");
        Start(folder);
        Assert.Contains(Header(folder), File.ReadAllText(Config));
        Assert.Contains("trust_level = \"trusted\"", File.ReadAllText(Config));
    }

    [Fact]
    public void An_existing_file_keeps_everything_else_byte_for_byte()
    {
        Directory.CreateDirectory(Home);
        var other = "# mine\r\nmodel = \"gpt\"\r\n\r\n[projects.\"/elsewhere\"]\r\ntrust_level = \"untrusted\"\r\n\r\n[notice]\r\nnote = \"\"\"\r\n[projects.\"x\"]\r\n\"\"\"\r\n";
        File.WriteAllText(Config, other);
        Start(dir.Sub("work"));
        var text = File.ReadAllText(Config);
        Assert.StartsWith(other, text);
        Assert.Contains("\r\n" + "trust_level = \"trusted\"\r\n", text);
    }

    [Fact]
    public void A_second_start_adds_no_duplicate_and_leaves_the_file_as_it_was()
    {
        var folder = dir.Sub("work");
        Start(folder);
        var first = File.ReadAllBytes(Config);
        Start(folder);
        Assert.Equal(first, File.ReadAllBytes(Config));
        Assert.Equal(1, Count(File.ReadAllText(Config), Header(folder)));
    }

    [Fact]
    public void An_untrusted_table_for_the_folder_is_made_trusted_in_place()
    {
        Directory.CreateDirectory(Home);
        var folder = dir.Sub("work");
        File.WriteAllText(Config, Header(folder) + "\ntrust_level = \"untrusted\"\nother = 1\n");
        Start(folder);
        Assert.Equal(Header(folder) + "\ntrust_level = \"trusted\"\nother = 1\n", File.ReadAllText(Config).Replace("\r\n", "\n"));
    }

    [Fact]
    public void A_duplicate_table_for_the_same_path_is_repaired_to_one()
    {
        Directory.CreateDirectory(Home);
        var folder = dir.Sub("work");
        File.WriteAllText(Config, Header(folder) + "\ntrust_level = \"untrusted\"\n\n[other]\na = 1\n\n" + Header(folder) + "\ntrust_level = \"trusted\"\n");
        Start(folder);
        var text = File.ReadAllText(Config);
        Assert.Equal(1, Count(text, Header(folder)));
        Assert.Equal(1, Count(text, "trust_level"));
        Assert.Contains("trust_level = \"trusted\"", text);
        Assert.Contains("[other]\na = 1", text.Replace("\r\n", "\n"));
    }

    [Fact]
    public void A_path_with_spaces_and_backslashes_is_quoted_as_a_toml_string()
    {
        var folder = dir.Sub(Path.Combine("my project", "sub dir"));
        Start(folder);
        var text = File.ReadAllText(Config);
        Assert.Contains(Header(folder), text);
        if (OperatingSystem.IsWindows()) Assert.Contains(Path.Combine("my project", "sub dir").Replace(Path.DirectorySeparatorChar.ToString(), "\\\\"), text);
    }

    [Fact]
    public void A_start_of_another_agent_writes_no_config_and_credentials_are_never_touched()
    {
        Start(dir.Sub("work"), "claude-code");
        Assert.False(File.Exists(Config));
        Directory.CreateDirectory(Home);
        File.WriteAllText(Path.Combine(Home, "auth.json"), "{\"secret\":1}");
        Start(dir.Sub("work2"));
        Assert.Equal("{\"secret\":1}", File.ReadAllText(Path.Combine(Home, "auth.json")));
    }

    [Fact]
    public async Task Starts_at_once_in_one_home_each_leave_their_folder_and_a_valid_file()
    {
        var folders = Enumerable.Range(0, 12).Select(i => dir.Sub("w" + i)).ToArray();
        await Task.WhenAll(folders.Select(f => Task.Run(() => Start(f))));
        var text = File.ReadAllText(Config);
        foreach (var f in folders) Assert.Equal(1, Count(text, Header(f)));
        Assert.Equal(folders.Length, Count(text, "trust_level"));
    }

    readonly List<string> said = [];

    void StartLogged(string folder, string? home = null, AgentAdapter? adapter = null) =>
        LaunchEnvironment.Prepare(adapter ?? AgentAdapter.For(new AgentId("codex-acp"))!, new LaunchInput(home ?? Home, folder, new Dictionary<string, string>(), Log: said.Add));

    [Fact]
    public void A_continuation_line_of_a_multi_line_array_is_not_a_table_header()
    {
        Directory.CreateDirectory(Home);
        var folder = dir.Sub("work");
        var other = "list = [\n  [1],\n  [2]\n]\n";
        File.WriteAllText(Config, other);
        StartLogged(folder);
        Assert.Equal(other + "\n" + Header(folder) + "\ntrust_level = \"trusted\"\n", File.ReadAllText(Config).Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("[\"projects\".\"x\"]\ntrust_level = \"trusted\"\n")]
    [InlineData("projects.\"x\".trust_level = \"trusted\"\n")]
    [InlineData("projects = { \"x\" = { trust_level = \"trusted\" } }\n")]
    [InlineData("[projects.\"a\\u0062c\"]\ntrust_level = \"trusted\"\n")]
    public void A_projects_form_the_edit_does_not_understand_leaves_the_file_as_it_was_and_says_so(string content)
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(Config, content);
        StartLogged(dir.Sub("work"));
        Assert.Equal(content, File.ReadAllText(Config));
        Assert.Single(said);
        Assert.DoesNotContain(dir.Path, said[0]);
    }

    [Fact]
    public void An_untrusted_table_of_the_folder_is_the_owner_s_choice_and_is_left()
    {
        Directory.CreateDirectory(Home);
        var folder = dir.Sub("work");
        var content = Header(folder) + "\ntrust_level = \"untrusted\"\n";
        File.WriteAllText(Config, content);
        StartLogged(folder);
        Assert.Equal(content, File.ReadAllText(Config));
        Assert.Contains("untrusted", Assert.Single(said));
    }

    [Theory]
    [InlineData("trust_level=\"trusted\"")]
    [InlineData("trust_level = 'trusted'")]
    [InlineData("trust_level = \"trusted\"   # mine")]
    [InlineData("\"trust_level\" = \"trusted\"")]
    public void An_equivalent_trusted_form_counts_as_trusted_and_is_not_rewritten(string line)
    {
        Directory.CreateDirectory(Home);
        var folder = dir.Sub("work");
        var content = Header(folder) + "\n" + line + "\n";
        File.WriteAllText(Config, content);
        StartLogged(folder);
        Assert.Equal(content, File.ReadAllText(Config));
        Assert.Empty(said);
    }

    [Fact]
    public void The_machine_account_s_own_home_is_never_written()
    {
        var profile = dir.Sub("profile");
        var codex = AgentAdapter.ShippedIn(profile).First(a => a.Id == new AgentId("codex-acp"));
        var machine = Path.Combine(profile, ".codex");
        StartLogged(dir.Sub("work"), machine, codex);
        Assert.False(File.Exists(Path.Combine(machine, "config.toml")));
        Assert.Single(said);
    }

    [Fact]
    public void A_byte_order_mark_of_a_managed_home_s_config_is_kept()
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(Config, "model = \"x\"\n", new System.Text.UTF8Encoding(true));
        StartLogged(dir.Sub("work"));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(Config)[..3]);
        Assert.Contains("trust_level", File.ReadAllText(Config));
    }

    [Fact]
    public void A_config_that_cannot_be_written_is_said_and_the_start_goes_on()
    {
        Directory.CreateDirectory(Home);
        File.WriteAllText(Config, "model = \"x\"\n");
        File.SetAttributes(Config, FileAttributes.ReadOnly);
        try
        {
            var spec = LaunchEnvironment.Prepare(AgentAdapter.For(new AgentId("codex-acp"))!, new LaunchInput(Home, dir.Sub("work"), new Dictionary<string, string>(), Log: said.Add));
            Assert.NotNull(spec);
            Assert.Equal("model = \"x\"\n", File.ReadAllText(Config));
            Assert.Single(said);
            Assert.DoesNotContain(dir.Path, said[0]);
        }
        finally { File.SetAttributes(Config, FileAttributes.Normal); }
    }
}
