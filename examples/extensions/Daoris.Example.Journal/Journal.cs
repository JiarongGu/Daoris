using Daoris.Extension;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;

namespace Daoris.Example.Journal;

/// <summary>Remembers what each finished session handed back and answers with it. It attaches at the kernel, beside the
/// core's services: it follows the runtime's facts, serves one request, and keeps nothing but what the record says.</summary>
public sealed class Journal : IExtension<IReadOnlyList<IService>>, IExtension<IReadOnlyList<DisplaySource>>, IService
{
    /// <summary>A door over this kind lets an agent read the journal.</summary>
    const string Read = "act.journal@1";
    const string Facts = "journal.facts";
    static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    public IReadOnlyList<IService> Extend(IReadOnlyList<IService> current, Start start) => [.. current, this];

    // The agent asks the service for the full journal. The person reads it in the window, where nothing has to be running.
    public IReadOnlyList<DisplaySource> Extend(IReadOnlyList<DisplaySource> current, Start start) => [.. current, JournalDisplay.Source];

    static SessionFact.Closed? Finished(Read read) =>
        SessionFact.Read(read.Message.Message) is SessionFact.Closed { Result: not null } closed ? closed : null;

    public Service Member { get; } = new("journal", [], [Read], []);

    public async Task<Task> OpenAsync(Handle handle, CancellationToken until)
    {
        List<string> entries = [];
        void Note(Read read)
        {
            if (Finished(read) is { } closed)
                entries.Add($"{read.Message.At:u} {closed.Session}: {closed.Result}");
        }
        var through = await handle.DeclareAndJoinAsync(Facts, [RuntimeProtocol.Closed], fromStart: true, until);
        while (await handle.ReadThroughAsync(Facts, through) is { } past) Note(past);
        await handle.DeclareAndJoinAsync(Member.Name, Member.Served, limit: 1, Lease, until: until);
        return ServeAsync();

        async Task ServeAsync()
        {
            while (await handle.ReadAsync() is { } read)
                if (read.Group == Facts) Note(read);
                else await handle.Acknowledge(read.Receipt, new(RuntimeProtocol.Done, read.Message.Message.Subject)
                    { Text = string.Join('\n', entries) });
        }
    }
}
