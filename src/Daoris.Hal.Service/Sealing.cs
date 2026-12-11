using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Hal.Service.Attributes;

namespace Daoris.Hal.Service;

/// <summary>The seal and the open, each of a value under the label the gate read, which is sealed in with it (`38-hal-service.md`, section 7).</summary>
sealed class Sealing(ISeal seal)
{
    const int Length = sizeof(int);
    static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>A seal or an open reaches no place: it runs beside every other act.</summary>
    public static object[] Reach(Message m) => [];

    public Reply Act(Taken taken)
    {
        var m = taken.Request.Message;
        try
        {
            var label = Text(m, HalProtocol.Label) ?? throw new ArgumentException("the act names no label");
            if (m.Subject != label) throw new ArgumentException($"the subject '{m.Subject}' is not the label '{label}'");
            if (taken.Attachment is not Confidential given) return Reply.Failed(FileFaultKind.Other, $"{m.Kind}'s value is its attachment, a Confidential");
            return new(null, "", m.Kind switch
            {
                HalProtocol.Seal => new Confidential(Seal(label, given.Bytes)),
                HalProtocol.Open => Open(label, given.Bytes, Fault.Damaged),
                _ => throw new UnreachableException($"{m.Kind} passed the service's kinds"),
            });
        }
        catch (ArgumentException e) { return Reply.Failed(FileFaultKind.BadName, e.Message); }
        catch (SealFault f) { return Reply.Failed(f.Kind, f.Message); }
        catch (Exception e) { return Reply.Failed(FileFaultKind.Other, e.Message); }
    }

    /// <summary>The value an envelope holds as text, its array zeroed; one that is not UTF-8 text is refused, its reason naming the label and none of it.</summary>
    public string OpenText(string label, ReadOnlySpan<byte> envelope, Fault another)
    {
        using var value = Open(label, envelope, another);
        try { return Strict.GetString(value.Bytes); }
        catch (DecoderFallbackException) { throw new ArgumentException($"the value sealed as '{label}' is not UTF-8 text"); }
    }

    /// <summary>The value an envelope holds, sealed under the label; one sealed under another answers <paramref name="another"/>, one not here or damaged
    /// that fault, each naming the label.</summary>
    Confidential Open(string label, ReadOnlySpan<byte> envelope, Fault another)
    {
        var name = Named(label);
        var frame = seal.Open(envelope) switch
        {
            Opened.Value v => v.Plain,
            Opened.NotHere n => throw new SealFault(Fault.NotHere, $"'{label}' does not open here now: {n.Why}"),
            Opened.Damaged d => throw new SealFault(Fault.Damaged, $"'{label}' will never open: {d.Why}"),
            _ => throw new UnreachableException("a value opens, is not here or is damaged"),
        };
        try
        {
            var named = frame.Length < Length ? -1 : BinaryPrimitives.ReadInt32LittleEndian(frame);
            if (named < 0 || named > frame.Length - Length) throw new SealFault(Fault.Damaged, $"'{label}' is not a value Hal sealed");
            if (!frame.AsSpan(Length, named).SequenceEqual(name)) throw new SealFault(another, $"the value was not sealed as '{label}'");
            return new Confidential(frame[(Length + named)..]);
        }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    /// <summary>Seals a frame of the label's length, the label and the value, zeroed once the platform has sealed it.</summary>
    byte[] Seal(string label, ReadOnlySpan<byte> value)
    {
        var name = Named(label);
        var frame = new byte[Length + name.Length + value.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, name.Length);
        name.CopyTo(frame, Length);
        value.CopyTo(frame.AsSpan(Length + name.Length));
        try { return seal.Seal(frame); }
        finally { CryptographicOperations.ZeroMemory(frame); }
    }

    /// <summary>A label as its frame holds it: refused where it is empty, or is not text (a lone surrogate), so one name never stands for two.</summary>
    static byte[] Named(string label) => label.Length > 0 ? Strict.GetBytes(label) : throw new ArgumentException("a label is a text, not empty");
}

/// <summary>A value that does not open as its act names it: the fault it answers, and why.</summary>
sealed class SealFault(Fault kind, string why) : Exception(why)
{
    public Fault Kind => kind;
}
