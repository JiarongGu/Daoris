namespace Daoris.Kernel;

/// <summary>One handling (note 43). Each member returns its index in the results. By default it uses the handle that began the unit.</summary>
public sealed class Unit
{
    readonly Handle owner;
    readonly List<Member> members = [];
    bool submitted;

    internal Unit(Handle owner) => this.owner = owner;

    /// <summary>Send a message, including a request. To follow an earlier member of this unit, pass its index as re.</summary>
    public int Send(Message message, Handle? by = null, int? re = null)
    {
        by ??= owner;
        return Add(by, new Command.Send(by.Consumer, message), re);
    }

    public int Acknowledge(long receipt, Message? answer = null, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.Ack(by.Consumer, receipt, answer));
    }

    public int GiveBack(long receipt, DateTimeOffset at, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.GiveBack(by.Consumer, receipt, at));
    }

    int Add(Handle by, Command command, int? re = null)
    {
        if (by.Attached() != owner.Attached()) throw new ArgumentException("a unit belongs to one kernel", nameof(by));
        lock (members)
        {
            CheckOpen();
            if (re < 0 || re >= members.Count) throw new ArgumentOutOfRangeException(nameof(re));
            members.Add(new Member(by, command, re));
            return members.Count - 1;
        }
    }

    /// <summary>Submit once. Results are in member order. Only the refusing member has its verdict and reason.
    /// All others are Undone with sequence zero. A record failure throws as for a single send.</summary>
    public Task<Sent[]> CommitAsync()
    {
        lock (members)
        {
            CheckOpen();
            submitted = true;
            return owner.Attached().Commit(owner, members);
        }
    }

    void CheckOpen()
    {
        if (submitted) throw new InvalidOperationException("the unit was already submitted");
    }

    internal readonly record struct Member(Handle By, Command Command, int? Re)
    {
        public Command Resolve(Sent[] results) => Re is { } i && Command is Command.Send send
            ? send with { Message = send.Message with { Re = results[i].Seq } } : Command;
    }
}
