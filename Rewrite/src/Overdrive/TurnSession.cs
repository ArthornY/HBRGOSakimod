using System.Collections.Immutable;

namespace HBRGOSakiMod.Overdrive;

/// <summary>Use stable card instance IDs. Copies of one card definition must
/// have different IDs. Use the deck origin for an OD copy of a permanent card.</summary>
public sealed record TurnSeat<TCard>(int Energy, ImmutableArray<TCard> Hand, Meter? Meter = null)
    where TCard : notnull
{
    public ImmutableArray<TCard> Draw { get; init; } = [];
    public ImmutableArray<TCard> Discard { get; init; } = [];
    public ImmutableArray<TCard> Exhaust { get; init; } = [];
    // Includes previously played powers that cannot enter a second OD deck.
    public ImmutableHashSet<TCard> Unavailable { get; init; } = [];
    public ImmutableHashSet<TCard> Removed { get; init; } = [];
    public bool Alive { get; init; } = true;
    public bool CanPlay { get; init; } = true;
    public bool Ready { get; init; }
    public bool ForcedReady { get; init; }

    internal TurnSeat<TCard> Resume(TurnSeat<TCard> extra)
    {
        if (!extra.Alive) return extra.Empty();
        var removed = Removed.Union(extra.Removed);
        ImmutableArray<TCard> Restore(ImmutableArray<TCard> cards) =>
            removed.IsEmpty ? cards : [.. cards.Where(card => !removed.Contains(card))];
        return this with
        {
            Meter = extra.Meter?.Finish(),
            Hand = Restore(Hand), Draw = Restore(Draw), Discard = Restore(Discard), Exhaust = Restore(Exhaust),
            Unavailable = Unavailable.Union(extra.Unavailable).Union(extra.Exhaust),
            Removed = removed
        };
    }

    internal TurnSeat<TCard> Empty() => new(0, [], Meter?.Finish())
    {
        Alive = Alive, CanPlay = false
    };
}

/// <summary>Permanent cards shuffled by the host's combat RNG, first drawn first.</summary>
public sealed record TurnDeck<TCard>(ImmutableArray<TCard> Order, int EnergyBonus = 0) where TCard : notnull;

public enum TurnPhase { Normal, Preparing, Playing, Closed }

/// <summary>One coordinator per encounter, shared by all allied players.
/// Host actions are serialized, using increasing positive tokens per activation.
/// Preparing exposes a proposed deal without spending the party's budget.</summary>
public sealed class TurnSession<TCard> where TCard : notnull
{
    private ImmutableDictionary<ulong, TurnSeat<TCard>>? suspended;
    private PartyBudget proposedBudget;
    private long lastToken;
    private ulong owner;

    public TurnPhase Phase { get; private set; }
    public PartyBudget Budget { get; private set; }
    public ImmutableDictionary<ulong, TurnSeat<TCard>> Players { get; private set; }
    public ImmutableDictionary<ulong, TurnSeat<TCard>>? Proposed { get; private set; }
    public TurnBonus Bonus => Phase == TurnPhase.Playing ? Players[owner].Meter!.Value.Bonus : new(0, 0, 1);

    public TurnSession(PartyBudget budget, IReadOnlyDictionary<ulong, TurnSeat<TCard>> players)
    {
        Budget = budget;
        Players = players.ToImmutableDictionary();
    }

    /// <summary>Leave interruptible false for a pending choice, card, personal
    /// extra turn, enemy phase or combat transition. No partial deal is published.</summary>
    public bool Prepare(long token, ulong ownerId, int level, IReadOnlyDictionary<ulong, TurnDeck<TCard>> decks,
        bool interruptible, bool reward = false)
    {
        if (Phase != TurnPhase.Normal || token <= lastToken || !interruptible ||
            !Players.TryGetValue(ownerId, out var source) || !source.Alive || source.Meter is not { } meter ||
            meter.Begin(Budget, level, reward) is not { } start ||
            !Players.Values.Any(p => p.Alive && !p.Ready)) return false;

        var plan = Players.ToBuilder();
        foreach (var (id, seat) in Players)
        {
            if (!seat.Alive) continue;
            if (!seat.CanPlay || seat.Meter is { Active: > 0 } || !decks.TryGetValue(id, out var deck)
                || deck.Order.IsDefault || seat.Hand.IsDefault || seat.Draw.IsDefault || seat.Discard.IsDefault
                || seat.Exhaust.IsDefault) return false;
            var excluded = seat.Unavailable.Union(seat.Removed).Union(seat.Exhaust);
            var cards = deck.Order.Where(card => !excluded.Contains(card)).ToImmutableArray();
            if (cards.Distinct().Count() != cards.Length) return false;
            var bonus = start.Meter.Bonus;
            int draw = Math.Min(bonus.Draw, cards.Length);
            long energy = bonus.EnergyFor(deck.EnergyBonus);
            if (energy is < 0 or > int.MaxValue) return false;
            plan[id] = seat with
            {
                Meter = id == ownerId ? start.Meter : seat.Meter,
                Hand = cards[..draw], Draw = cards[draw..], Discard = [], Exhaust = [],
                Energy = (int)energy, Ready = false, ForcedReady = false
            };
        }

        lastToken = token;
        owner = ownerId;
        Proposed = plan.ToImmutable();
        proposedBudget = start.Budget;
        Phase = TurnPhase.Preparing;
        return true;
    }

    public bool Accept(long token)
    {
        if (Phase != TurnPhase.Preparing || token != lastToken) return false;
        suspended = Players;
        Players = Proposed!;
        Budget = proposedBudget;
        Proposed = null;
        Phase = TurnPhase.Playing;
        return true;
    }

    public bool Cancel(long token)
    {
        if (Phase != TurnPhase.Preparing || token != lastToken) return false;
        Proposed = null;
        Phase = TurnPhase.Normal;
        return true;
    }

    private bool Playing(long token) => Phase == TurnPhase.Playing && token == lastToken;
    private bool CanUpdate(long token) => Playing(token) || (Phase == TurnPhase.Normal && token == 0);

    /// <summary>The host tracks pile changes, votes, deaths and energy. Use
    /// token zero for normal play. The coordinator retains control of meters.</summary>
    public bool Update(long token, ulong id, TurnSeat<TCard> state)
    {
        if (!CanUpdate(token) || !Players.TryGetValue(id, out var previous) || !previous.Alive ||
            state.Energy < 0 || state.Hand.IsDefault || state.Draw.IsDefault ||
            state.Discard.IsDefault || state.Exhaust.IsDefault) return false;
        var next = state with
        {
            Meter = previous.Meter,
            Removed = previous.Removed.Union(state.Removed),
            Unavailable = previous.Unavailable.Union(state.Unavailable)
        };
        Players = Players.SetItem(id, next);
        return true;
    }

    /// <summary>Apply an amount already deduplicated by the player's ChargeLedger.</summary>
    public bool Credit(long token, ulong id, decimal amount)
    {
        if (!CanUpdate(token) || amount <= 0 || !Players.TryGetValue(id, out var seat) ||
            !seat.Alive || seat.Meter is not { Unit: > 0 } meter) return false;
        Players = Players.SetItem(id, seat with { Meter = meter.Credit(amount) });
        return true;
    }

    /// <summary>Reward upgrades affect further damage and charge capacity.
    /// Entry energy, draw and the original paid level stay unchanged.</summary>
    public bool Promote(long token, int level)
    {
        if (!Playing(token)) return false;
        var seat = Players[owner];
        var meter = seat.Meter!.Value;
        var promoted = meter.Promote(level);
        if (promoted == meter) return false;
        Players = Players.SetItem(owner, seat with { Meter = promoted });
        return true;
    }

    /// <summary>Once accepted the turn settles once, including an interrupted
    /// turn. Only living participants regain their suspended cards and votes.</summary>
    public bool Finish(long token)
    {
        if (!Playing(token)) return false;
        var normal = suspended!.ToBuilder();
        foreach (var (id, seat) in Players)
            if (normal[id].Alive) normal[id] = normal[id].Resume(seat);
        Players = normal.ToImmutable();
        suspended = null;
        Phase = TurnPhase.Normal;
        return true;
    }

    public bool EndCombat(Victory? victory = null)
    {
        if (Phase == TurnPhase.Closed) return false;
        suspended = Proposed = null;
        Players = Players.ToImmutableDictionary(p => p.Key,
            p => p.Value.Empty() with { Meter = p.Value.Meter?.Reset() });
        if (victory is { } room) Budget = Budget.Win(room);
        Phase = TurnPhase.Closed;
        return true;
    }
}
