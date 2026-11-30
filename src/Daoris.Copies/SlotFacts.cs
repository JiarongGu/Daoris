namespace Daoris.Copies;

/// <summary>One step of a keeper's act on a slot, in the repository's fact log. Every act writes its intent before and its end
/// after; a slot whose last fact is an intent was cut off. Acts: make, take, save, free, remove. A take's end names the lease, or
/// none when the take failed and the slot stayed free.</summary>
internal sealed record SlotFact(string Act, int Slot, string Phase, string? Lease = null, string? Holder = null, string? Branch = null, string? Save = null)
{
    public const string Intent = "intent", End = "end";
}

internal enum SlotState { Making, Free, Leased, Removing }

/// <summary>The slots as the log leaves them: never stored, always this fold.</summary>
internal static class SlotFold
{
    public static Dictionary<int, SlotState> Of(IEnumerable<SlotFact> facts)
    {
        var slots = new Dictionary<int, SlotState>();
        foreach (var f in facts)
        {
            var intent = f.Phase == SlotFact.Intent;
            switch (f.Act)
            {
                case "make": slots[f.Slot] = intent ? SlotState.Making : SlotState.Free; break;
                case "take" when !intent: slots[f.Slot] = f.Lease is null ? SlotState.Free : SlotState.Leased; break;
                case "free" when !intent: slots[f.Slot] = SlotState.Free; break;
                case "remove":
                    if (intent) slots[f.Slot] = SlotState.Removing; else slots.Remove(f.Slot);
                    break;
            }
        }
        return slots;
    }
}
