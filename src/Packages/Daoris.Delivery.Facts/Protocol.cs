using Daoris.Runtime.Protocol;

namespace Daoris.Delivery;

/// <summary>What the record calls the steps of a submission. Each fact's subject is the task it was submitted for. The inner layers' wiring tests link
/// this file on its own.</summary>
public static class DeliveryProtocol
{
    /// <summary>The commit that is checked, one check of it, its landing, and how the submission ended.</summary>
    public const string Pinned = "delivery.candidate@1", Checked = "delivery.check@1", Landing = "delivery.landing@1", Finished = "delivery.finished@1";
    /// <summary>Work took the submission back.</summary>
    public const string Cancelled = "task.cancelled@1";
    /// <summary>A reader's report on it.</summary>
    public const string ReadBack = "task.read@1";
    /// <summary>A step of the submission failed and is tried again, with the reason. The board shows it until the next progress.</summary>
    public const string Retrying = "delivery.retrying@1";
    /// <summary>Who says what a check or a landing found.</summary>
    public const string Author = RuntimeProtocol.ServicePrefix + "delivery";
}
