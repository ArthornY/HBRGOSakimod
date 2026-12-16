namespace HBRGOSakiMod.Overdrive;

/// <summary>The room and award number distinguish late network packets from a
/// second grant to the same player. The ordinal advances within a multi-turn award.</summary>
public sealed record PersonalOrder(string Room, ulong Owner, long Award, int Ordinal);
public enum PersonalPhase { Idle, Drawing, Playing, Flushing }

public sealed class PersonalQueue(string room)
{
    private readonly Queue<(ulong owner, long id, int count)> awards = new();
    private long sequence;
    private int offset;
    public PersonalOrder? Active { get; private set; }
    public PersonalPhase Phase { get; private set; }
    public bool Ending { get; private set; }
    public bool Busy => Active != null || awards.Count != 0;
    public PersonalOrder? Next => Active == null && awards.TryPeek(out var item)
        ? new(room, item.owner, item.id, offset) : null;

    public void Grant(ulong owner, int count)
    {
        if (count > 0) awards.Enqueue((owner, checked(++sequence), count));
    }

    public void SkipUnavailable(Func<ulong, bool> available)
    {
        while (awards.TryPeek(out var item) && !available(item.owner))
        {
            awards.Dequeue();
            offset = 0;
        }
    }

    public bool Begin(ulong sender, PersonalOrder order)
    {
        if (order.Owner != sender || order != Next) return false;
        Active = order;
        Phase = PersonalPhase.Drawing;
        if (++offset == awards.Peek().count)
        {
            awards.Dequeue();
            offset = 0;
        }
        return true;
    }

    public bool Drawn(PersonalOrder order)
    {
        if (Active != order || Phase != PersonalPhase.Drawing) return false;
        Phase = PersonalPhase.Playing;
        return true;
    }

    // A forced end can arrive while the draw hooks are awaiting a choice.
    public bool EndVote(ulong owner)
    {
        if (Active?.Owner != owner) return false;
        Ending = true;
        return true;
    }

    public bool StartFlush(ulong sender, PersonalOrder order)
    {
        if (Active != order || sender != order.Owner || Phase != PersonalPhase.Playing || !Ending)
            return false;
        Phase = PersonalPhase.Flushing;
        return true;
    }

    public bool Release(PersonalOrder order)
    {
        if (Active != order) return false;
        Active = null;
        Ending = false;
        Phase = PersonalPhase.Idle;
        return true;
    }
}
