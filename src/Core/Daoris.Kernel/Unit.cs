namespace Daoris.Kernel;

/// <summary>One handling (note 43). Single commands return their index in the results. By default they use the handle that began the unit.</summary>
public sealed class Unit : IDisposable
{
    readonly Handle owner;
    readonly Microkernel kernel;
    readonly List<Member> members = [];
    bool closed;

    internal Unit(Handle owner) => (this.owner, kernel) = (owner, owner.Attached());
    internal Handle Owner => owner;

    /// <summary>After CommitAsync returns, the one kernel time at which the members were judged, even on refusal.</summary>
    public DateTimeOffset JudgedAt { get; internal set; }

    /// <summary>Add a taking group's declaration and the owner's join to this unit, in that order.</summary>
    public void DeclareAndJoin(string group, IEnumerable<string> kinds, int limit, TimeSpan lease, bool startAtCommit = false)
    {
        Send(Handle.TakingGroup(group, kinds, limit, lease, startAtCommit));
        Send(owner.Join(group));
    }

    /// <summary>Send a message, including a request. To follow an earlier member of this unit, pass its index as re.</summary>
    public int Send(Message message, Handle? by = null, int? re = null)
    {
        by ??= owner;
        return Add(by, new Command.Send(by.Consumer, message), re);
    }

    /// <summary>Send with a waiter. Commit arms cancellation as for Handle.CallAsync. A refused unit ends every call
    /// with kernel.refused. If the commit throws, its answer tasks fail with it.</summary>
    public (int Index, Task<Answer> Answer) Call(Message message, Handle? by = null, int? re = null, CancellationToken cancel = default, long? forReceipt = null) =>
        Wait(by ?? owner, new Command.Send((by ?? owner).Consumer, message, Call: true, ForReceipt: forReceipt), re, cancel);

    /// <summary>Commit work on the request by passing it on. Its take can go back for another reader
    /// to collect the replies even after the original take-by deadline.</summary>
    public (int Index, Task<Answer> Answer) Forward(long receipt, Message message) =>
        Wait(owner, new Command.Send(owner.Consumer, message, Call: true, ForReceipt: receipt, Forward: true));

    /// <summary>Wait on a previous send under the same gate as a resend. An unused key returns Unread with sequence zero and stays unused.</summary>
    public Task<Answer> Rejoin(string key, CancellationToken cancel = default) =>
        Wait(owner, new Command.Rejoin(owner.Consumer, key), cancel: cancel).Answer;

    (int Index, Task<Answer> Answer) Wait(Handle by, Command command, int? re = null, CancellationToken cancel = default)
    {
        var caller = new Waits.Caller(by, cancel);
        return (Add(by, command, re, caller), caller.Done.Task);
    }

    /// <summary>Withdraw a send if it still waits. For a request under a different maker, the unit's owner
    /// can seek permission to withdraw for that subject. A refusal undoes the unit.</summary>
    public int Withdraw(string key, Handle? by = null, string? forSubject = null)
    {
        by ??= owner;
        return Add(by, new Command.Withdraw(by.Consumer, key, owner.Consumer, forSubject));
    }

    /// <summary>Commit this take's start before outside dispatch. The take stays open. Its message's sequence is the result.</summary>
    public int Start(long receipt, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.Start(by.Consumer, receipt));
    }

    public int Acknowledge(long receipt, Message? answer = null, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.Ack(by.Consumer, receipt, answer));
    }

    /// <summary>As <see cref="Handle.Change"/>, beside whatever else this unit records.</summary>
    public int Change(long receipt, Message message, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.Change(by.Consumer, receipt, message));
    }

    /// <summary>As <see cref="Handle.Refuse"/>, beside whatever else this unit records.</summary>
    public int Refuse(long receipt, string reason, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.Refuse(by.Consumer, receipt, reason));
    }

    public int GiveBack(long receipt, DateTimeOffset at, Handle? by = null)
    {
        by ??= owner;
        return Add(by, new Command.GiveBack(by.Consumer, receipt, at));
    }

    int Add(Handle by, Command command, int? re = null, Waits.Caller? caller = null)
    {
        if (by.Attached() != owner.Attached()) throw new ArgumentException("a unit belongs to one kernel", nameof(by));
        lock (members)
        {
            CheckOpen();
            if (re < 0 || re >= members.Count) throw new ArgumentOutOfRangeException(nameof(re));
            members.Add(new Member(by, command, re, caller));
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
            closed = true;
            return kernel.Commit(this, members);
        }
    }

    /// <summary>Abandon an unsubmitted unit. Once submitted, the loop owns its calls.</summary>
    public void Dispose()
    {
        lock (members)
        {
            if (closed) return;
            closed = true;
            foreach (var member in members)
                member.Caller?.Finish(new Answer(0, null, Kinds.Refused, "the unit was abandoned", null));
        }
    }

    void CheckOpen()
    {
        if (closed) throw new InvalidOperationException("the unit was already submitted or abandoned");
    }

    internal readonly record struct Member(Handle By, Command Command, int? Re, Waits.Caller? Caller)
    {
        public Command Resolve(Sent[] results) => Re is { } i && Command is Command.Send send
            ? send with { Message = send.Message with { Re = results[i].Seq } } : Command;
    }
}
