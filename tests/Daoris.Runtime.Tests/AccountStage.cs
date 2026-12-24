using System.IO.Pipelines;
using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime.Tests;

/// <summary>A check of an account whose provider's program is played by the test. Every start plays anew, and its end closes what it writes.</summary>
public sealed class AccountStage(Func<AccountStage.Program, Task> play) : AccountProcess
{
    public sealed record Program(string[] Command, StreamReader Input, StreamWriter Output, List<JsonElement> Sent)
    {
        public async Task<JsonElement?> Read()
        {
            if (await Input.ReadLineAsync() is not { } line) return null;
            Sent.Add(JsonElement.Parse(line));
            return Sent[^1];
        }

        public Task Write(object message) => Output.WriteLineAsync(message as string ?? JsonSerializer.Serialize(message));
    }

    /// <summary>Every message the driver sent, over all its programs.</summary>
    public List<JsonElement> Sent { get; } = [];
    public void Submit(string code) => Paste(code);
    public override IDictionary<string, string> LocalVariables { get; } = new Dictionary<string, string>();
    public override string Folder => "/work";

    public override async Task<T> RunAsync<T>(string[] command, Func<ProgramStreams, Func<Task<double?>>, CancellationToken, Task<T>> exchange, CancellationToken ct)
    {
        Pipe input = new(), output = new();
        var program = Task.Run(async () =>
        {
            using var reader = new StreamReader(input.Reader.AsStream());
            await using var writer = new StreamWriter(output.Writer.AsStream()) { NewLine = "\n", AutoFlush = true };
            await play(new(command, reader, writer, Sent));
        }, ct);
        using var streams = new ProgramStreams(input.Writer.AsStream(), output.Reader.AsStream(), Stream.Null, () => { });
        try { return await exchange(streams, async () => { await program; return 0; }, ct); }
        finally
        {
            await input.Writer.CompleteAsync();
            await program.WaitAsync(ct);
        }
    }
}
