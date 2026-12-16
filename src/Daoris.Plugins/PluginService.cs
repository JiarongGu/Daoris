using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Plugins;

/// <summary>Take only admitted tool requests. The worker holds the take through the
/// reply. Loss after take interrupts it, never launches a second copy of the program.</summary>
public sealed partial class PluginService
{
    readonly RecordWrites writes;
    readonly HalClient hal;
    readonly string? path;
    readonly CancellationTokenSource closing = new();
    readonly ConcurrentDictionary<string, TaskCompletionSource<Message>> exits = [];
    Handle Handle => writes.Handle;

    PluginService(RecordWrites writes, string? path) => (this.writes, hal, this.path) = (writes, new(writes.Handle), path);

    public static async Task<PluginService> OpenAsync(Handle handle, TimeSpan lease, TimeProvider clock, CancellationToken until,
        string? path = null)
    {
        var writes = new RecordWrites(handle, clock, lease, TimeSpan.FromMilliseconds(100));
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, Member.Served, int.MaxValue, lease, until: until), until);
        return new(writes, path);
    }

    public async Task RunAsync()
    {
        List<Task> workers = [];
        Task<Read?>? next = null;
        try
        {
            while (true)
            {
                next ??= Handle.ReadAsync();
                var ready = await Task.WhenAny([next, .. workers]);
                if (ready != next)
                {
                    workers.Remove(ready);
                    await ready;
                    continue;
                }
                if (await next is not { } read) break;
                next = null;
                if (read.Request) workers.Add(ServeAsync(read));
                else
                {
                    using var attachment = read.Attachment;
                    var m = read.Message.Message;
                    if (m.Kind == HalProtocol.ProcEnded && m.Subject.LastIndexOf('/') is > 0 and var split &&
                        m.Attrs[HalProtocol.AttrNames.For] == Value.Of(Handle.Consumer))
                        exits.GetValueOrDefault(m.Subject[..split])?.TrySetResult(m);
                    await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt), closing.Token);
                }
            }
        }
        catch (ObjectDisposedException) { }
        finally
        {
            closing.Cancel();
            try { await Task.WhenAll(workers); }
            catch (ObjectDisposedException) { }
            catch (OperationCanceledException) { }
            closing.Dispose();
        }
    }

    async Task ServeAsync(Read read)
    {
        using var attachment = read.Attachment;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, closing.Token);
        var ct = stop.Token;
        var message = read.Message.Message;
        Message? reply = null;
        var renew = RenewAsync(read, stop);
        try
        {
            if (read.Group != Member.Name || read.Sender is not { } sender ||
                sender.Attrs["session"] is not Value.Text session || sender.Attrs["role"] is not Value.Text role ||
                sender.Attrs["place"] is not Value.Texts scopes || message.Subject != session.V ||
                !Glob.Word(Member.Served[0], message.Kind))
                throw new JsonException("Broadcast a plugin tool request from its session.");

            // The caller supplies arguments only. Resolve the program from the kernel's
            // sender stamp, including the helper's inherited role and place.
            var attrs = Attrs.None.With("role", role);
            string repository = "";
            foreach (var scope in scopes.V)
            {
                if (Scope.Of($"settings/{scope}.json") is not ({ } named, false)) throw new JsonException("Invalid place.");
                var name = named.Name[(scope.IndexOf('/') + 1)..];
                if (named == Scope.Repository(name)) attrs = attrs.With("repository", repository = name);
                else if (named == Scope.Workspace(name)) attrs = attrs.With("workspace", name);
                else if (named == Scope.Room(name)) attrs = attrs.With("room", name);
                else throw new JsonException("Invalid scope.");
            }
            var explained = await OwedAsync(async () =>
            {
                var answer = await Handle.CallAsync(new(ConfigurationService.Explain, session.V)
                    { Request = true, Deadline = writes.Deadline, Attrs = attrs }, cancel: ct);
                return answer.Reply?.Message ?? throw new IOException(answer.Reason ?? answer.Word);
            }, ct);
            if (explained.Kind != ConfigurationService.Explained) throw new JsonException(explained.Text);
            var given = Given.FromBody(explained.Body);
            var nameOfTool = message.Kind["act.".Length..^2];
            if (given.Doors.GetValueOrDefault(nameOfTool) is not { Plugin: { } plugin } door || door.Kind != message.Kind)
                throw new JsonException("This tool is not installed here.");
            var input = JsonElement.Parse(message.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
            door.ValidateInput(input);
            var text = await RunProgramAsync(plugin, repository, read.Message, input, ct);
            reply = new(Done, message.Subject) { Text = text };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception e) when (e is not ObjectDisposedException || !closing.IsCancellationRequested)
        {
            reply = new(Refused, message.Subject) { Text = e.Message };
        }
        finally
        {
            stop.Cancel();
            await renew;
        }
        if (!closing.IsCancellationRequested)
            await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt, read.Ended.IsCancellationRequested ? null : reply), closing.Token);
    }

    async Task RenewAsync(Read read, CancellationTokenSource stop)
    {
        try
        {
            var wait = read.RenewAfter(writes.Clock.GetUtcNow());
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(wait, writes.Clock, stop.Token);
                if ((await writes.RetryAsync(() => Handle.Renew(read.Receipt), stop.Token)).Verdict != Verdict.Admitted)
                {
                    stop.Cancel();
                    return;
                }
                wait = writes.Lease / 2;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch { stop.Cancel(); throw; }
    }

    // Only repeat an operation known to be safe. Once Hal may have started a
    // program a missing answer is an interruption, never a second tool invocation.
    async Task<T> OwedAsync<T>(Func<Task<T>> call, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            try { return await call(); }
            catch (Exception e) when (e is not ObjectDisposedException &&
                (e is IOException or InvalidOperationException or HalFault || Handle.IsTransient(e)))
            {
                await Task.Delay(writes.Backoff, writes.Clock, ct);
            }
        }
    }
}
