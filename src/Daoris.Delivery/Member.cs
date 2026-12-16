using Daoris.Kernel;

namespace Daoris.Delivery;

// The charter is also linked on its own by the inner layers' wiring tests.
public sealed partial class DeliveryService
{
    public const string Prove = "delivery.prove@1", Accepted = "delivery.accepted@1", Refused = "delivery.refused@1";
    public const string Pinned = "delivery.candidate@1", Checked = "delivery.check@1", Finished = "delivery.finished@1";
    public const string Cancelled = "task.cancelled@1"; // published by Work
    public const string Reading = "delivery.reading@1", ReadBack = "task.read@1";
    public const string Landing = "delivery.landing@1";
    const string Opened = "delivery.opened@1", Held = "delivery.held@1", Retrying = "delivery.retrying@1";

    const string Opening = "delivery.group@1";
    public static Service Member { get; } = new("delivery", [Opened, Pinned, Held, Opening, Checked, Reading, Landing, Finished, Retrying], [Prove], []);
}
