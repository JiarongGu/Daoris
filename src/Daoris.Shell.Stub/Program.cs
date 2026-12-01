// The stand-in for the window's shell, in tests: what the host sees of the real shell, with a named pipe where the page would be. The host starts it as
// the real shell is started, with two anonymous pipes as its standard input and output. Each line the host writes is relayed to the test's end of
// the named pipe `DAORIS_STANDIN_PIPE` and each line the test writes there is relayed to the host, so the test is the page. It judges nothing.
using System.IO.Pipes;
using System.Text;

var name = Environment.GetEnvironmentVariable("DAORIS_STANDIN_PIPE") ?? throw new InvalidOperationException("DAORIS_STANDIN_PIPE names the pipe the test connects to");
await using var page = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
await page.WaitForConnectionAsync();

var utf8 = new UTF8Encoding(false);
var toPage = new StreamWriter(page, utf8) { AutoFlush = true, NewLine = "\n" };
var toHost = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };

async Task Relay(Stream from, StreamWriter to)
{
    var reader = new StreamReader(from, Encoding.UTF8);
    while (await reader.ReadLineAsync() is { } line) await to.WriteLineAsync(line);
}

// The host's end closing ends the shell, as a closed window ends it; the test's end closing ends the seat the same way.
await Task.WhenAny(Relay(Console.OpenStandardInput(), toPage), Relay(page, toHost));
