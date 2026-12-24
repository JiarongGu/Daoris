using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Text.Json;
using Daoris.Extension;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>Which assembly of a folder is the extension. Each folder holds real assemblies, as a build leaves them.</summary>
public sealed class NativePluginTests : IDisposable
{
    readonly Scratch folder = new();
    readonly AssemblyLoadContext written = new("written", isCollectible: true);

    public void Dispose()
    {
        written.Unload();
        folder.Dispose();
    }

    /// <summary>Build one assembly with one class, which is an extension unless told otherwise, and keeps a field of each type it uses.</summary>
    Type Build(string name, Type[]? uses = null, bool extends = true, Type? parent = null, bool visible = true, Type[]? asks = null)
    {
        var assembly = new PersistedAssemblyBuilder(new(name), typeof(object).Assembly);
        var type = assembly.DefineDynamicModule(name).DefineType($"{name}.Part", visible ? TypeAttributes.Public : TypeAttributes.NotPublic, parent);
        if (asks is null) type.DefineDefaultConstructor(MethodAttributes.Public);
        else type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, asks).GetILGenerator().Emit(OpCodes.Ret);
        foreach (var used in uses ?? []) type.DefineField($"its{used.Assembly.GetName().Name}", used, FieldAttributes.Private);
        if (extends)
        {
            var drivers = typeof(IReadOnlyList<IDriver>);
            type.AddInterfaceImplementation(typeof(IExtension<IReadOnlyList<IDriver>>));
            var code = type.DefineMethod("Extend", MethodAttributes.Public | MethodAttributes.Virtual, drivers, [drivers, typeof(Start)]).GetILGenerator();
            code.Emit(OpCodes.Ldarg_1);
            code.Emit(OpCodes.Ret);
        }
        type.CreateType();
        assembly.Save(folder.Sub($"{name}.dll"));
        return written.LoadFromStream(new MemoryStream(File.ReadAllBytes(folder.Sub($"{name}.dll")))).GetType($"{name}.Part")!;
    }

    /// <summary>The list a build leaves beside an assembly, of itself and the packages it was given.</summary>
    void List(string name, params string[] packages) => File.WriteAllText(folder.Sub($"{name}.deps.json"), JsonSerializer.Serialize(new
    {
        runtimeTarget = new { name = ".NETCoreApp,Version=v10.0" },
        targets = new Dictionary<string, object>
        {
            [".NETCoreApp,Version=v10.0"] = packages.Prepend(name).ToDictionary(p => $"{p}/1.0.0", p => new
            {
                dependencies = p == name ? packages.ToDictionary(n => n, _ => "1.0.0") : [],
                runtime = new Dictionary<string, object> { [$"{p}.dll"] = new { } },
            }),
        },
        libraries = packages.Prepend(name).ToDictionary(p => $"{p}/1.0.0", _ => new { type = "project", serviceable = false, sha512 = "" }),
    }));

    string Refusal() => Assert.ThrowsAny<Exception>(() => NativePlugin.Inspect(folder.Path)) is var e && Extensions.Refuses(e)
        ? e.Message : throw new InvalidOperationException("The person would not be told.", e);

    /// <summary>What is installed, and that a start makes that extension's own parts and no others.</summary>
    string Entry()
    {
        var found = NativePlugin.Inspect(folder.Path);
        var part = Assert.Single(NativePlugin.Load(folder.Sub(found.Assembly)));
        Assert.Equal(found.Name, part.GetType().Assembly.GetName().Name);
        Assert.IsAssignableFrom<IExtension<IReadOnlyList<IDriver>>>(part);   // by this host's own types
        return found.Name;
    }

    // The library's name comes first and last in turn, so the order of the files decides nothing.
    [Theory]
    [InlineData("Any"), InlineData("Zed")]
    public void An_extension_that_uses_another_is_the_one_the_folder_holds(string library)
    {
        Build("Mine", uses: [Build(library)]);
        Assert.Equal("Mine", Entry());
    }

    [Fact]
    public void What_an_extension_uses_through_a_library_is_not_a_second_one()
    {
        Build("Mine", uses: [Build("Between", uses: [Build("Any")], extends: false)]);
        Assert.Equal("Mine", Entry());
    }

    [Fact]
    public void A_package_that_no_type_of_the_extension_uses_is_told_by_the_list_of_its_build()
    {
        Build("Any");
        Build("Mine");
        List("Mine", "Any");
        Assert.Equal("Mine", Entry());
    }

    [Fact]
    public void An_extension_can_leave_the_contract_to_the_class_it_derives_from()
    {
        Build("Mine", extends: false, parent: Build("Any"));
        Assert.Equal("Mine", Entry());
    }

    [Fact]
    public void Only_the_extension_must_be_one_that_a_start_can_make()
    {
        var library = Build("Any", asks: [typeof(string)]);
        Assert.Contains("Any.Part", Refusal());
        Build("Mine", uses: [library]);
        Assert.Equal("Mine", Entry());
    }

    [Fact]
    public void Two_extensions_that_do_not_use_each_other_are_refused_and_what_both_use_is_not_named()
    {
        var shared = Build("Any");
        Build("Mine", uses: [shared]);
        Build("Yours");
        List("Mine", "Any");
        List("Yours", "Any");
        var refusal = Refusal();
        Assert.Contains("Mine, Yours", refusal);
        Assert.DoesNotContain("Any", refusal);
    }

    [Fact]
    public void A_class_that_is_not_public_is_named_and_what_it_uses_is_not_installed_for_it()
    {
        Build("Mine", uses: [Build("Any")], visible: false);
        Assert.Contains("Mine.Part", Refusal());
    }

    [Fact]
    public void A_damaged_list_is_refused_by_name()
    {
        Build("Mine");
        File.WriteAllText(folder.Sub("Mine.deps.json"), "{");
        Assert.Contains("Mine.deps.json", Refusal());
    }
}
