using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Testing;

namespace Daoris.Views.Tests;

static class GateCard
{
    // A child with no allow makes the kernel publish an actual gate ask.
    public static async Task<Message> Question(Microkernel kernel, Handle config, FakeClock clock)
    {
        await config.DeclareAndJoinAsync(ConfigurationService.Asks, [Kinds.Ask], int.MaxValue, FakeClock.Lease);
        var child = await config.SendAdmittedAsync(ConfigurationService.OpenConsumer("work", Attrs.None));
        await using var maker = kernel.Attach(child.Made!.Value);
        await maker.SendAsync(new("work@1", "work"));
        var gate = await config.ReadAsync().WaitAsync(Patience.Token);
        return new(ConfigurationService.Ask, "work")
        {
            Request = true, Deadline = clock.Now + FakeClock.Lease, Re = gate!.Message.Seq,
            Attrs = Attrs.None.With("watchEnd", "true"),
            Body = $$"""{"kind":"work@1","subject":"work","doors":[],"once":true,"refuse":true,"held":{{gate.Message.Message.Re}},"input":"held"}""",
        };
    }
}
