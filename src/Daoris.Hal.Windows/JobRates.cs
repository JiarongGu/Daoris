namespace Daoris.Hal.Windows;

/// <summary>A processor share as a job's rate: in 1/10,000 of what is around it, the machine's processors, or, in a job inside
/// one that has a rate, that job's share, since a nested job's rate is a share of its parent's (design 56's spike-5);
/// floored to the grain, at least one, at most all of it.</summary>
static class JobRates
{
    public const uint Whole = 10_000;

    public static uint Rate(double processors, double? around, int machine)
    {
        var of = around ?? machine;
        return (uint)Math.Clamp(Math.Floor(Math.Min(processors, of) / of * Whole), 1, Whole);
    }

    /// <summary>The processors' worth a rate holds a job to.</summary>
    public static double Held(uint rate, double? around, int machine) => rate * (around ?? machine) / Whole;
}
