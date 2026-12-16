using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.CompilerServices;
using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Runs;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;

namespace HBRGOSakiMod.Runtime;

/// <summary>The character controller owns choices, persistent counters, buffs and player-side DP.
/// Read must be side-effect free. Prepare may request input only for a committed play.</summary>
public interface IThirtyOneOHost
{
    SenseRun Senses { get; set; }
    Situation Read(ThirtyOneOModel card);
    ValueTask<Situation> Prepare(PlayerChoiceContext choices, CardPlay play);
    ValueTask Apply(PlayerChoiceContext choices, CardPlay play, Effect effect);
    ValueTask HitSelf(PlayerChoiceContext choices, int damage);
    void Record(CardPlay play, ResolvedCard result);
    void RolledHearts(int amount);
    ValueTask AfterPlay(PlayerChoiceContext choices, CardPlay play, ResolvedCard result);
    int ExtraHeartCapacity => 0;
    IReadOnlyList<RollModifier> Modifiers(CardPlay play) => [];
    Hit ModifyHit(Creature enemy, Hit hit) => hit;
}

public sealed class ThirtyOneOBinding : IDisposable
{
    private static readonly ConditionalWeakTable<Player, ThirtyOneOBinding> Active = new();

    /// <summary>Lookup for the registration layer. Reading this table never creates or injects models.</summary>
    public static FrozenDictionary<string, Type> Models { get; } = typeof(ThirtyOneOModel).Assembly
        .GetExportedTypes().Where(type => type.IsSubclassOf(typeof(ThirtyOneOModel)) && !type.IsAbstract)
        .ToFrozenDictionary(type => type.GetCustomAttribute<CustomIDAttribute>()!.ID, StringComparer.Ordinal);

    internal CombatSession Session { get; }
    internal IThirtyOneOHost Host { get; }

    public ThirtyOneOBinding(CombatSession session, IThirtyOneOHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        if (session.Owner.Creature.CombatState != session.Battle)
            throw new ArgumentException("A live encounter is required.", nameof(session));
        var key = session.Owner.Character.Id.Entry;
        if (key != Roster.ThirtyOneO.Id && key != "HBRGO_SAKI_MOD_CHARACTER_" + Roster.ThirtyOneO.Id)
            throw new ArgumentException("Expected a 31O controller.", nameof(session));
        Session = session;
        Host = host;
        Active.Add(session.Owner, this);
    }

    public void Dispose()
    {
        if (Active.TryGetValue(Session.Owner, out var current) && current == this)
            Active.Remove(Session.Owner);
    }

    internal static ThirtyOneOBinding? Resolve(ThirtyOneOModel card) =>
        card.IsMutable && card.Owner is { } player && Active.TryGetValue(player, out var entry)
        && entry.Session.Battle == player.Creature.CombatState ? entry : null;

    internal async Task Execute(ThirtyOneOModel card, PlayerChoiceContext choices, CardPlay play)
    {
        if (play.Card != card || card.Id.Entry != card.Rule.Key)
            throw new InvalidOperationException("Mismatched card identity.");
        var input = await Host.Prepare(choices, play);
        if (Resolve(card) != this) throw new InvalidOperationException("The encounter changed during selection.");
        ValueTask Apply(Effect effect) => Host.Apply(choices, play, effect);
        var result = await Session.OnPlay(choices, play, input, Apply, Host.Modifiers(play), Host.ModifyHit);
        Host.Record(play, result);
        Host.Senses = await Session.Settle(choices, result, Host.Read(card), Host.Senses, Apply,
            damage => Host.HitSelf(choices, damage), Host.RolledHearts, Host.ExtraHeartCapacity);
        await Host.AfterPlay(choices, play, result);
    }
}
