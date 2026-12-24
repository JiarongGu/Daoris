using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Daoris.Extension;

namespace Daoris.Host;

/// <summary>One native plugin's assemblies in this process. They are its own, whatever another plugin brings under the same names.
/// What this host is built from stays the host's, so both sides mean the same thing by a driver, a platform or a message.</summary>
sealed class NativePlugin : AssemblyLoadContext
{
    readonly AssemblyDependencyResolver resolver;

    NativePlugin(string entry, bool reading) : base(NameOf(entry), isCollectible: reading) => resolver = Resolver(entry);

    static string NameOf(string file) => Path.GetFileNameWithoutExtension(file);

    /// <summary>Finds what an assembly was built with, by the list its build left beside it (`.deps.json`).</summary>
    static AssemblyDependencyResolver Resolver(string file)
    {
        try { return new(file); }
        catch (InvalidOperationException e) { throw new FormatException(e.Message, e); }   // it names the list, and what is wrong with it
    }

    // The framework, by the list this process started with, then this host and everything it references.
    static readonly Lazy<IReadOnlySet<string>> Shared = new(() =>
    {
        var names = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator)
            .Where(file => !file.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
            .Select(NameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        void Add(AssemblyName name)
        {
            if (!names.Add(name.Name!)) return;
            foreach (var next in Default.LoadFromAssemblyName(name).GetReferencedAssemblies()) Add(next);
        }
        Add(typeof(NativePlugin).Assembly.GetName());
        return names;
    });

    protected override Assembly? Load(AssemblyName name) => Shared.Value.Contains(name.Name!) ? null
        : resolver.ResolveAssemblyToPath(name) is { } path ? Open(path) : null;

    protected override nint LoadUnmanagedDll(string name) =>
        resolver.ResolveUnmanagedDllToPath(name) is { } path ? LoadUnmanagedDllFromPath(path) : 0;

    // A file that is only being read stays free to move.
    Assembly Open(string path) => IsCollectible ? LoadFromStream(new MemoryStream(File.ReadAllBytes(path))) : LoadFromAssemblyPath(path);

    /// <summary>The names an assembly references, by its metadata alone. A file that is no assembly references nothing.</summary>
    static List<string> References(string file)
    {
        try
        {
            using var image = new PEReader(File.OpenRead(file));
            if (!image.HasMetadata) return [];
            var data = image.GetMetadataReader();
            return [.. data.AssemblyReferences.Select(r => data.GetString(data.GetAssemblyReference(r).Name))];
        }
        catch (BadImageFormatException) { return []; }
    }

    /// <summary>Each assembly directly in a folder with all it stands on, itself included. What it uses is in its references. A package it was built with
    /// and does not use is only in its build's list, and lies in the folder all the same. The host's own assemblies end the search.</summary>
    static Dictionary<string, HashSet<string>> Foundations(string folder)
    {
        var names = Directory.GetFiles(folder, "*.dll").Select(NameOf).Where(name => !Shared.Value.Contains(name)).ToList();
        List<string> Direct(string name)
        {
            var file = Path.Combine(folder, $"{name}.dll");
            var used = References(file);
            if (!File.Exists(Path.ChangeExtension(file, ".deps.json"))) return used;   // without a list the resolver finds whatever is in the folder
            var resolver = Resolver(file);
            return [.. used, .. names.Where(other => resolver.ResolveAssemblyToPath(new() { Name = other }) is not null)];
        }
        var direct = names.ToDictionary(name => name, Direct, StringComparer.OrdinalIgnoreCase);
        HashSet<string> Under(string name)
        {
            HashSet<string> all = new(StringComparer.OrdinalIgnoreCase);
            void Add(string next)
            {
                if (all.Add(next) && direct.TryGetValue(next, out var more)) more.ForEach(Add);
            }
            Add(name);
            return all;
        }
        return names.ToDictionary(name => name, Under, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What the one extension directly in a folder is. An extension that another there stands on is part of that one, as any library is: a start
    /// makes the parts of the one alone. None of its code runs.</summary>
    internal static InstalledExtension Inspect(string folder)
    {
        List<InstalledExtension> found = [];
        var foundations = Foundations(folder);
        // Whatever stands on another has all of its foundations and itself besides, so it comes first.
        foreach (var (name, under) in foundations.OrderByDescending(f => f.Value.Count).ThenBy(f => f.Key, StringComparer.Ordinal))
        {
            if (!under.Contains(typeof(IExtension).Assembly.GetName().Name!) || found.Any(f => foundations[NameOf(f.Assembly)].Contains(name))) continue;
            var file = Path.Combine(folder, $"{name}.dll");
            var context = new NativePlugin(file, reading: true);
            try
            {
                var assembly = context.Open(file);
                if (Parts(assembly) is not { Count: > 0 } parts)
                {
                    // Passed over, it would leave a library it stands on to be installed in its place.
                    if (Array.Find(assembly.GetTypes(), Extends) is { } hidden) throw new ArgumentException($"{hidden.FullName} implements IExtension and is not public.");
                    continue;
                }
                if (parts.Find(p => p.GetConstructor(Type.EmptyTypes) is null) is { } closed)
                    throw new ArgumentException($"{closed.FullName} needs a public constructor without parameters.");
                var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
                    ?? $"{assembly.GetName().Version}";
                found.Add(new(assembly.GetName().Name!, version, Path.GetFileName(file), "", Extended(parts)));
            }
            finally { context.Unload(); }
        }
        return found switch
        {
            [var one] => one,
            [] => throw new ArgumentException($"{folder} holds no extension of Daoris: no assembly in it has a public class that implements IExtension."),
            _ => throw new ArgumentException($"{folder} holds more than one extension: {string.Join(", ", found.Select(f => f.Name).Order(StringComparer.Ordinal))}. "
                + "None of them was built with another, so each is installed from a folder of its own."),
        };
    }

    static bool Extends(Type type) => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IExtension));

    static List<Type> Parts(Assembly assembly) => [.. assembly.GetExportedTypes().Where(Extends).OrderBy(t => t.FullName, StringComparer.Ordinal)];

    /// <summary>The names of the contracts these parts extend.</summary>
    internal static IReadOnlyList<string> Extended(IEnumerable<Type> parts)
    {
        static IEnumerable<string> Of(Type part)
        {
            var contracts = part.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IExtension<>))
                .Select(i => i.GenericTypeArguments[0]).ToList();
            if (contracts.Count == 0) throw new ArgumentException($"{part.FullName} extends nothing.");
            return contracts.Select(type => Composition.Contracts.FirstOrDefault(c => c.Type == type)?.Name ?? throw new ArgumentException(
                $"{part.FullName} extends {type}, which this Daoris does not offer. It offers {string.Join(", ", Composition.Contracts.Select(c => c.Name))}."));
        }
        return [.. parts.SelectMany(Of).Distinct().Order(StringComparer.Ordinal)];
    }

    /// <summary>Its parts, made once for this process.</summary>
    internal static IReadOnlyList<IExtension> Load(string file)
    {
        const BindingFlags constructor = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DoNotWrapExceptions;
        return [.. Parts(new NativePlugin(file, reading: false).LoadFromAssemblyPath(file))
            .Select(part => (IExtension)Activator.CreateInstance(part, constructor, null, null, null)!)];
    }
}
