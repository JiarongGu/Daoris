using System.Text.Json;
using Daoris.Extension;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;

namespace Daoris.Example.Daybook.Tests;

/// <summary>What Daoris is to a service: a kernel, the machine behind Hal, and the runtime it stands before. The kernel and Hal are the real ones, on a folder
/// made for the test. The runtime is played by the test, as whoever serves your kinds would be.</summary>
sealed class Bench : IAsyncDisposable
{
    static readonly TimeSpan Lease = TimeSpan.FromSeconds(20), Backoff = TimeSpan.FromMilliseconds(100);
    static readonly Service Runtime = new("runtime", [RuntimeProtocol.Closed], [RuntimeProtocol.Start], []), Person = new("person", [], [], []);

    readonly CancellationTokenSource patience = new(TimeSpan.FromSeconds(30));
    readonly string folder;
    readonly SqliteStore store;
    readonly Microkernel kernel;
    readonly WindowsPlatform platform = new();
    readonly Daybook book = new();
    Task hal = Task.CompletedTask, reading = Task.CompletedTask;

    public Handle Service { get; private set; }
    public Handle TheRuntime { get; }
    public Handle ThePerson { get; }
    public CancellationToken Patience => patience.Token;
    public string Pages => Path.Combine(folder, "daybook");

    Bench(string folder)
    {
        this.folder = folder;
        // The one step a host takes with a declaration: every service joins one charter, and one that claims another's kind is refused here.
        var services = book.Member.After([HalService.Member, Runtime, Person]);
        store = new(Path.Combine(folder, "record.db"));
        kernel = Microkernel.Open(store, TimeProvider.System, Charter.Of(services), Backoff, Lease);
        (TheRuntime, ThePerson, Service) = (kernel.Attach(kernel.Members[1]), kernel.Attach(kernel.Members[2]), kernel.Attach(kernel.Members[3]));
    }

    /// <summary>Opens the record in a folder, a new one or one a bench before it left, and the service on it.</summary>
    public static async Task<Bench> OpenAsync(string? folder = null, Settings? settings = null)
    {
        var bench = new Bench(folder ?? Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "scratch", $"{Guid.NewGuid():N}")).FullName);
        if (settings is not null) bench.Write(JsonSerializer.Serialize(settings, JsonSerializerOptions.Web));
        var platform = bench.platform;
        bench.hal = (await HalService.OpenAsync(bench.kernel.Attach(bench.kernel.Members[0]), platform.Files, platform.Processes, platform.Load, many: 4, Lease,
            TimeProvider.System, bench.Patience)).RunAsync();
        await bench.TheRuntime.DeclareAndJoinAsync("runtime", Runtime.Served, limit: 1, Lease, until: bench.Patience);
        await bench.ThePerson.DeclareAndJoinAsync("person", [ExtensionProtocol.Status, Daybook.Written], fromStart: false, bench.Patience);
        Assert.Same(bench.book, Assert.Single(bench.book.Extend([], new Start(platform.Paths.FromSystem(bench.folder).Text, TimeProvider.System))));
        await bench.JoinAsync();
        return bench;
    }

    async Task JoinAsync() => reading = await book.OpenAsync(Service, Patience);

    /// <summary>What a host does with a service that failed: another handle for the same consumer, and the service opened again.</summary>
    public async Task ReopenAsync()
    {
        await Service.DisposeAsync();
        await reading.WaitAsync(Patience);
        Service = kernel.Attach(kernel.Members[3]);
        await JoinAsync();
    }

    public void Write(string settings)
    {
        Directory.CreateDirectory(Pages);
        File.WriteAllText(Path.Combine(Pages, "daybook.json"), settings);
    }

    /// <summary>The person begins a conversation. The runtime answers, and what it was given comes back.</summary>
    public async Task<string> BeginAsync(string brief, Attrs? attrs = null)
    {
        var started = ThePerson.CallAsync(new(RuntimeProtocol.Start, "a")
            { Body = brief, Attrs = attrs ?? Attrs.None, Request = true, Deadline = DateTimeOffset.UtcNow + Lease }, cancel: Patience);
        var read = (await TheRuntime.ReadAsync(Patience))!;
        await TheRuntime.Acknowledge(read.Receipt, new(RuntimeProtocol.Started, "a"));
        Assert.Equal(RuntimeProtocol.Started, (await started).Reply?.Message.Kind);
        return read.Message.Message.Body;
    }

    public Task FinishAsync(string session, string result) => TheRuntime.SendAdmittedAsync(new(RuntimeProtocol.Closed, session)
        { Body = JsonSerializer.Serialize(new SessionFact.Closed(session, result), JsonSerializerOptions.Web) });

    public async Task<Answer> AskAsync() => await ThePerson.CallAsync(new(Daybook.Ask, "today") { Request = true, Deadline = DateTimeOffset.UtcNow + Lease }, cancel: Patience);

    /// <summary>The next thing the service tells, of the kind and as the test looks for it.</summary>
    public async Task<Message> ToldAsync(string kind, Func<Message, bool>? fits = null)
    {
        while (true)
            if ((await ThePerson.ReadAsync(Patience))?.Message.Message is { } message && message.Kind == kind && fits?.Invoke(message) != false) return message;
    }

    /// <summary>Close everything and leave the folder, for another bench to open.</summary>
    public async Task<string> CloseAsync()
    {
        await Service.DisposeAsync();
        await reading.WaitAsync(Patience);
        await kernel.DisposeAsync();
        await hal.WaitAsync(Patience);
        store.Dispose();
        return folder;
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync();
        Directory.Delete(folder, recursive: true);
        patience.Dispose();
    }
}
