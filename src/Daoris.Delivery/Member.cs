using Daoris.Kernel;
using static Daoris.Delivery.DeliveryProtocol;

namespace Daoris.Delivery;

// The charter is also linked on its own by the inner layers' wiring tests.
public sealed partial class DeliveryService
{
    public const string Prove = "delivery.prove@1", Accepted = "delivery.accepted@1", Refused = "delivery.refused@1";
    public const string Reading = "delivery.reading@1";
    const string Opened = "delivery.opened@1", Held = "delivery.held@1";
    // On an outcome: the untracked files its writer was told of.
    const string LeftUntracked = "untracked";

    const string Opening = "delivery.group@1";
    public static Service Member { get; } = new("delivery", [Opened, Pinned, Held, Opening, Checked, Reading, Landing, Finished, Retrying], [Prove], []);
}
