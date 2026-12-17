using Daoris.Admission;
using Daoris.Hal.Protocol;

namespace Daoris.Views;

public sealed record AdmissionPlace(string Kind, string Key, string Repository, string Session,
    Cost Estimate, Cost? Reserved, Words State, IReadOnlyList<string> Groups);

public sealed record MachineView(DateTimeOffset At, long Total, long Available, int Processors, double Idle,
    Cost Headroom, IReadOnlyList<AdmissionPlace> Places, IReadOnlyList<ProgramReading> Programs)
{
    public static MachineView? Of(LoadReading? sample) => sample is null ? null :
        new(sample.At, sample.Total, sample.Available, sample.Processors, sample.Idle, sample.Headroom,
            [.. sample.Places.Select(p => new AdmissionPlace(p.Kind, p.Key, p.Repository, p.Session, p.Estimate, p.Reserved,
                p.Wait is { } wait ? SessionHeader.Room(wait) :
                    new(p.Reserved is null ? "machine.waiting" : p.Squeezed ? "machine.squeezed" : "machine.holding"), p.Groups))],
            sample.Programs);
}
