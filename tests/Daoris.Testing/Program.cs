using System.Collections;
using System.Diagnostics;
using System.Text;
using Daoris.Testing;

// The stub agent as a process of its own: its console, variables, folder and id given to the one logic an in-memory process runs too (StubAgent).
// One line is one write: the console's own writer cuts a long line into 256-character writes, and a reader taking a line the stub wrote in pieces has stalled on the later pieces until the stub ended.
var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { AutoFlush = true };
Console.SetOut(output);
Console.InputEncoding = new UTF8Encoding(false);
return StubAgent.Run(new ProgramIo
{
    Arguments = args, Input = Console.OpenStandardInput(), Output = output.BaseStream, In = Console.In, Out = Console.Out, Error = Console.Error,
    Environment = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.OrdinalIgnoreCase),
    Folder = Directory.GetCurrentDirectory(), Id = Environment.ProcessId,
    Again = arguments => { using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = false, CreateNoWindow = true })!; return child.Id; },
    Exit = Environment.Exit,
});
