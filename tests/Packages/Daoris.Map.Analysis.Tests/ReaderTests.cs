namespace Daoris.Map.Tests;

public class ReaderTests
{
    static readonly string[] Kinds = [.. MapDeclaration.StarterKinds, "asset"];
    static readonly Readers Starters = new(Readers.Starters);

    [Fact]
    public void Aliases_consume_the_target_at_the_alias_line_including_scoped_packages()
    {
        Assert.Equal(["consumes package npm/other@2", "consumes package npm/@team/lib@3", "consumes package npm/@team/core@3"],
            Read("package.json", """
                {"dependencies":{
                "kit":"npm:other@1"},"devDependencies":{
                "web":"npm:@team/lib@^3","db":"npm:@team/core"}}
                """));
        Assert.Throws<Unreadable>(() => Read("package.json", """{"dependencies":{"kit":"npm:"}}"""));
    }

    [Fact]
    public void A_self_provider_leaves_the_external_candidates_to_the_matcher()
    {
        static ProjectRead Project(string name, params Side[] sides)
        {
            var none = ProjectRead.None(name);
            return none with
            {
                Coverage = none.Coverage with { Commit = "tip" },
                Files = [new("openapi.yml", "blob", "openapi", 1, [.. sides.Select(side => new Found(side, new("api", "shop"), 1))], null, [])],
            };
        }
        var app = Project("app", Side.Consumes, Side.Provides);
        MapReport Report(params string[] offers) => new ProjectMap([app, .. offers.Select(name => Project(name, Side.Provides))]).Report("app")!;
        Assert.Empty(Report().Unmatched);
        Assert.Equal("one", Assert.Single(Report("one").Uses).Key.Provider);
        Assert.Empty(Report("one", "two").Uses);
        Assert.Equal(["one", "two"], Assert.Single(Report("one", "two").Ambiguous).Candidates);
    }

    [Theory]
    [InlineData("kit")]
    [InlineData("npm/")]
    [InlineData("/kit")]
    [InlineData("@scope/kit")]
    public void A_declared_package_needs_an_ecosystem_and_a_name(string key)
    {
        var error = Assert.Throws<Unreadable>(() => Read("daoris.json",
            $$"""{"provides":[{"kind":"Package","key":"{{key}}"}]}"""));
        Assert.Contains("ecosystem", error.Message);
    }

    [Fact]
    public void Double_quoted_yaml_decodes_keys_and_scalars_before_matching()
    {
        Assert.Equal(["consumes infra image/web@3"], Read("compose.yml", "\"serv\\u0069ces\":\n  app:\n    image: \"w\\x65b:2\""));
        Assert.Equal(["provides api A \"B\" # 测@2"], Read("openapi.yaml", "info:\n  title: \"A \\\"B\\\" # \\U00006D4B\" # note"));
        Assert.Throws<Unreadable>(() => Read("openapi.yaml", "info:\n  title: \"\\q\""));
    }

    [Fact]
    public void Locations_follow_JSON_properties_even_after_a_nested_namesake_and_through_escapes()
    {
        Assert.Equal(["provides package npm/right@3", "consumes package npm/a@5"],
            Read("package.json", "{\n\"author\":{\"name\":\"wrong\"},\n\"name\":\"right\",\n\"dependencies\":{\n\"\\u0061\":\"1\"}}"));
        Assert.Equal(["consumes asset same@3", "consumes api same@4"],
            Read("daoris.json", "{\n\"consumes\":[\n{\"kind\":\"asset\",\"key\":\"same\"},\n{\"kind\":\"api\",\"key\":\"same\"}]}"));
    }

    [Theory]
    [InlineData("services:\n  app:\n    image: web\n  db: [pg]")]
    [InlineData("services:\n  app:\n    image: [web]")]
    [InlineData("services:\n  app:\n    image: 'broken")]
    [InlineData("services:\n  - image: db")]
    [InlineData("services:\n  app:\n    image: old\n    image: new")]
    [InlineData("services:\n  app:\n    image: kit\n---\nservices:\n  app:\n    image: two")]
    [InlineData("services:\n  app:\n    image: $REGISTRY\n  cache:\n    image: # unspecified")]
    [InlineData("services:\n  app:\n    image: !reset web")]
    [InlineData("services:\n  app:\n    image: *gone")]
    public void Yaml_that_does_not_say_every_image_leaves_no_partial_answer(string text) =>
        Assert.Throws<Unreadable>(() => Read("compose.yml", text));

    [Fact]
    public void Yaml_that_merges_itself_or_never_ends_its_nesting_is_answered_all_the_same()
    {
        Assert.Equal(["consumes infra image/web@4"], Read("compose.yml", "services:\n  app: &app\n    <<: *app\n    image: web"));
        Assert.Contains("nested", Assert.Throws<Unreadable>(() => Read("openapi.yaml", "info: " + new string('[', 100_000))).Message);
        Assert.Empty(Read("compose.yml", "# nothing yet\n"));
    }

    [Fact]
    public void A_compose_file_as_people_write_it_tells_its_images_beside_lists_flow_style_and_shared_parts()
    {
        var text = """
            x-shared: &shared
              restart: unless-stopped
              image: shop/worker:2
            services:
              web:
                build: { context: ., args: ["MODE=release"] }
                image: shop/web:latest
                ports:
                  - "8080:80"
                depends_on: [db, mail]
              mail:
                <<: *shared
                environment:
                  - QUEUE=letters
              db:
                image: postgres:16
                command: >
                  postgres
                  -c shared_buffers=256MB
            """;

        Assert.Equal(["provides infra image/shop/web@7", "consumes infra image/shop/worker@3", "consumes infra image/postgres@16"], Read("compose.yaml", text));
        Assert.Equal(["provides api Shop API@3"], Read("openapi.yaml", "openapi: 3.1.0\ninfo:\n  title: Shop API\nservers:\n  - url: https://shop.example.test\ntags: [orders]\n"));
    }

    [Fact]
    public void A_build_with_a_variable_image_does_not_provide_the_service_name() =>
        Assert.Empty(Read("compose-test.yml", "services:\n  app:\n    build: .\n    image: " + "$" + "{REGISTRY}/web"));

    /// <summary>The halves a file reports as `provides|consumes kind key@line`.</summary>
    static string[] Read(string path, string text) =>
        [.. Starters.Read(path, text, Kinds)!.Halves.Select(h => $"{(h.Side == Side.Provides ? "provides" : "consumes")} {h.Surface.Kind} {h.Surface.Key}@{h.Line}")];

    [Fact]
    public void A_package_manifest_provides_its_name_and_consumes_each_dependency_section_and_one_with_no_name_provides_nothing()
    {
        var text = "{\n  \"name\": \"lib-a\",\n  \"dependencies\": { \"x\": \"1\" },\n  \"devDependencies\": {\n    \"y\": \"1\"\n  },\n  \"peerDependencies\": { \"z\": \"1\" },\n  \"optionalDependencies\": { \"w\": \"1\" }\n}\n";

        Assert.Equal(["provides package npm/lib-a@2", "consumes package npm/x@3", "consumes package npm/y@5", "consumes package npm/z@7", "consumes package npm/w@8"], Read("pkg/package.json", text));
        Assert.Equal(["consumes package npm/x@2"], Read("package.json", "{\n  \"dependencies\": { \"x\": \"1\" }\n}\n"));
    }

    [Fact]
    public void A_project_file_provides_its_package_id_then_assembly_then_file_name_and_consumes_package_references_and_project_references_that_leave_the_repository()
    {
        string Project(string head, string items) => $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n{head}  </PropertyGroup>\n  <ItemGroup>\n{items}  </ItemGroup>\n</Project>\n";

        Assert.Equal(["provides package nuget/Pkg.Id@3", "consumes package nuget/Some.Library@7", "consumes package nuget/Other@8"],
            Read("src/A/A.csproj", Project("    <PackageId>Pkg.Id</PackageId>\n    <AssemblyName>Asm</AssemblyName>\n", "    <PackageReference Include=\"Some.Library\" Version=\"1\" />\n    <ProjectReference Include=\"..\\..\\..\\o\\Other.csproj\" />\n")));
        Assert.Equal(["provides package nuget/Asm@3"], Read("src/A/A.csproj", Project("    <AssemblyName>Asm</AssemblyName>\n", "    <ProjectReference Include=\"..\\B\\B.csproj\" />\n")));   // a project of the same repository is no dependency between repositories
        Assert.Equal(["provides package nuget/A@1"], Read("src/A/A.csproj", Project("", "")));
    }

    [Fact]
    public void A_project_property_reads_as_the_project_files_name_and_any_other_is_a_note_and_never_a_key()
    {
        string Project(string id, string reference) => $"<Project>\n  <PropertyGroup>\n    <PackageId>{id}</PackageId>\n  </PropertyGroup>\n  <ItemGroup>\n    <ProjectReference Include=\"{reference}\" />\n  </ItemGroup>\n</Project>\n";

        var named = Starters.Read("src/Lib/Lib.csproj", Project("$(MSBuildProjectName).Pkg", "$(Root)/o/Other.csproj"), Kinds)!;
        var unresolved = Starters.Read("src/Lib/Lib.csproj", Project("$(Prefix).Lib", "..\\..\\..\\o\\Other.csproj"), Kinds)!;

        Assert.Equal(["provides package nuget/Lib.Pkg@3"], named.Halves.Select(h => $"provides {h.Surface.Kind} {h.Surface.Key}@{h.Line}"));
        Assert.Contains(named.Notes, n => n.Contains("unresolved property") && n.Contains("$(Root)"));
        Assert.Equal(["consumes package nuget/Other@6"], unresolved.Halves.Select(h => $"consumes {h.Surface.Kind} {h.Surface.Key}@{h.Line}"));
        Assert.Contains(unresolved.Notes, n => n.Contains("unresolved property") && n.Contains("$(Prefix)"));
    }

    [Fact]
    public void A_compose_image_written_with_a_variable_is_a_note_never_skipped_in_silence()
    {
        var read = Starters.Read("compose.yaml", "services:\n  web:\n    image: \"${REGISTRY}/web:1\"\n  db:\n    image: postgres\n", Kinds)!;

        Assert.Equal(["image/postgres"], read.Halves.Select(h => h.Surface.Key));
        Assert.Contains(read.Notes, n => n.Contains("line 3") && n.Contains("variable"));
    }

    [Fact]
    public void A_compose_file_provides_the_image_a_service_builds_and_consumes_the_image_a_service_runs_with_its_tag_and_digest_cut()
    {
        var text = "# stack\nservices:\n  web:\n    build: .\n    image: shop-web:latest\n  worker:\n    build:\n      context: .\n  db:\n    image: \"postgres:16\"\n  cache:\n    image: reg.example.test:5000/team/cache@sha256:abc\n";

        Assert.Equal(["provides infra image/shop-web@5", "provides infra image/worker@6", "consumes infra image/postgres@10", "consumes infra image/reg.example.test:5000/team/cache@12"], Read("docker-compose.yml", text));
    }

    [Theory]
    [InlineData("openapi.yaml", "openapi: 3.0.3\ninfo:\n  title: Shop API\n  version: 1\n", "provides api Shop API@3")]
    [InlineData("api/swagger.yml", "swagger: '2.0'\ninfo:\n  version: 1\n  title: 'Old API'  # quoted\n", "provides api Old API@4")]
    [InlineData("docs/openapi.json", "{\n  \"openapi\": \"3.0.0\",\n  \"info\": {\n    \"title\": \"Json API\"\n  }\n}\n", "provides api Json API@4")]
    public void A_spec_file_provides_its_title_as_an_api(string path, string text, string expected) => Assert.Equal([expected], Read(path, text));

    [Fact]
    public void A_spec_with_no_title_is_unreadable()
    {
        Assert.Contains("info.title", Assert.Throws<Unreadable>(() => Read("openapi.yaml", "openapi: 3.0.3\ninfo:\n  version: 1\n")).Message);
    }

    [Fact]
    public void A_declaration_provides_and_consumes_what_it_lists_and_refuses_an_entry_with_no_key_or_of_a_kind_the_workspace_has_not_listed()
    {
        var declared = "{\n  \"provides\": [\n    { \"kind\": \"asset\", \"key\": \"bundle-a\" }\n  ],\n  \"consumes\": [{ \"kind\": \"schema\", \"key\": \"save\" }],\n  \"checks\": []\n}\n";

        Assert.Equal(["provides asset bundle-a@3", "consumes schema save@5"], Read("daoris.json", declared));
        Assert.Contains("key", Assert.Throws<Unreadable>(() => Starters.Read("daoris.json", "{\"provides\":[{\"kind\":\"asset\"}]}", Kinds)).Message);
        Assert.Contains("game-mod", Assert.Throws<Unreadable>(() => Starters.Read("daoris.json", "{\"provides\":[{\"kind\":\"game-mod\",\"key\":\"k\"}]}", Kinds)).Message);
        Assert.Empty(Read("daoris.json", "{\"checks\":[]}"));
    }

    [Theory]
    [InlineData("package.json", "npm")]
    [InlineData("web/package.json", "npm")]
    [InlineData("src/A/A.fsproj", "dotnet")]
    [InlineData("docker-compose.override.yaml", "compose")]
    [InlineData("compose.yml", "compose")]
    [InlineData("v2.openapi.json", "openapi")]
    [InlineData("daoris.json", "declared")]
    [InlineData("package-lock.json", null)]
    [InlineData("src/daoris.json", null)]   // only the repository's own declaration, at its root
    [InlineData("src/main.go", null)]
    public void A_path_is_claimed_by_one_reader_or_by_none(string path, string? reader) => Assert.Equal(reader, Starters.Claim(path)?.Name);
}
