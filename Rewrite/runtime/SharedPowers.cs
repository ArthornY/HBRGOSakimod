using BaseLib.Utils.Attributes;
using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace HBRGOSakiMod.Runtime;

public abstract class SharedDebuff : PowerModel
{
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Counter;
}

[CustomID("HANGING_SHOT_POWER")]
public sealed class HangingArrows : SharedDebuff
{
    public override async Task BeforeSideTurnStart(PlayerChoiceContext choices, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (Applier?.Player is not { } player || Applier.Side != side || !Owner.IsHittable || Amount <= 0) return;
        await WorldBattle.Hit(choices, player, null, Owner, new Hit(Amount) { DpMultiplier = 1.25m });
        if (Owner.IsAlive) await PowerCmd.Remove(this);
    }
}

[CustomID("MIDSUMMER_HELL_CURSE_POWER")]
public sealed class MidSummerCurse : SharedDebuff
{
    [SavedProperty] public CardType LastCardType { get; private set; }
    [SavedProperty] public int ConsecutiveCardCount { get; private set; }
    public override async Task AfterCardPlayedLate(PlayerChoiceContext choices, CardPlay play)
    {
        var source = play.Card.Owner;
        if (!Owner.IsAlive || source == null || source.Creature.Side == Owner.Side ||
            play.Card is YoHbrgoSaki || play.Card.Type == CardType.None) return;
        if (LastCardType != play.Card.Type) ConsecutiveCardCount = 0;
        LastCardType = play.Card.Type;
        if (++ConsecutiveCardCount < 3) return;
        ConsecutiveCardCount = 0;
        await WorldBattle.Hit(choices, source, null, Owner, new Hit(Math.Max(1, Owner.MaxHp * .1m * Amount))
            { Route = HitRoute.Unblockable, Kind = HitKind.Fixed });
    }
}

[CustomID("ANGRY_IZUMI_YUKI_POWER")]
public sealed class IzumiAnger : SharedDebuff
{
    private MoveState? previous;
    public override Task AfterCardPlayedLate(PlayerChoiceContext choices, CardPlay play)
    {
        if (play.Target != Owner || play.Card is not EhehePeroroHbrgoSaki || Owner.Monster is not { } monster)
            return Task.CompletedTask;
        previous ??= monster.NextMove;
        var forced = new MoveState("FORCED_ATTACK_MOVE", async _ =>
        {
            var old = previous;
            previous = null;
            await DamageCmd.Attack(1 + Amount).FromMonster(monster).Execute(null);
            if (Owner.IsAlive) await PowerCmd.Remove(this);
            if (old != null && Owner.IsAlive) monster.SetMoveImmediate(old, forceTransition: true);
        }, new SingleAttackIntent(() => 1 + Amount)) { FollowUpState = previous };
        monster.SetMoveImmediate(forced, forceTransition: true);
        return Task.CompletedTask;
    }
}
