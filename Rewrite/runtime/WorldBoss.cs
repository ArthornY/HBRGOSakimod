using HBRGOSakiMod.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;

namespace HBRGOSakiMod.Runtime;

public abstract partial class WorldMonster
{
    internal static HitResult Filter(EnemyBoard board, Creature target, Player player, HitResult hit, bool? critical = null)
    {
        if (target.Monster is not FlatHand { special.Warped: true } boss) return hit;
        if (player.GetRelic<SoulOfAnchor>() is not { } soul || SharedPlay.For(player)?.FateDraw > 0)
            critical = null;
        else critical ??= soul.History.Entries.LastOrDefault().Result?.Best.Critical ?? false;
        return boss.special.Accepts(critical, hit.Damage) ? hit : new(board.Read(target), 0, 0, 0, 0);
    }

    internal void CancelCheck()
    {
        if (special == null || !Creature.IsAlive) return;
        special.Break();
        if (NextMove?.Id is "DIVIDE_EXPLOSION_MOVE" or "DP_REMAINING_CHECK_MOVE" &&
            Creature.CombatState is { } battle)
            SetMoveImmediate(actions[Choose(Creature, battle.RunState.Rng.MonsterAi)], true);
    }

    private async Task RemoveLock(PlayerChoiceContext context, int layers)
    {
        if (Creature.GetPower<ShieldLockPower>() is not { } shield || await shield.LoseLayers(context, layers))
            special.Warp();
    }

    private async Task ThirdPhase(PlayerChoiceContext context)
    {
        var battle = Creature.CombatState!;
        foreach (var player in battle.Players)
        {
            var target = player.Creature;
            if (!target.IsAlive) continue;
            int score = battle.RunState.Rng.Niche.NextInt(1, 101);
            if (score < 100)
                await CardPileCmd.AddToCombatAndPreview<Dazed>(target, PileType.Draw, 3, player, CardPilePosition.Random);
            if (score < 75)
            {
                await PowerCmd.Apply<FrailPower>(context, target, 99, Creature, null);
                await PowerCmd.Apply<VulnerablePower>(context, target, 99, Creature, null);
            }
            if (score < 50)
            {
                await PowerCmd.Apply<StrengthPower>(context, target, -2, Creature, null);
                await PowerCmd.Apply<DexterityPower>(context, target, -2, Creature, null);
            }
            if (score < 25) await PowerCmd.Apply<MindRotPower>(context, target, 2, Creature, null);
            if (score == 1) await CreatureCmd.SetMaxHp(target, 1);
        }
    }
}

public sealed partial class GoldHopper
{
    private bool rewarded;
    public override async Task AfterAddedToRoom()
    {
        await base.AfterAddedToRoom();
        if (!Creature.IsEnemy || WorldBattle.Enemies(Creature) is not { } enemies) return;
        enemies.Prepare(Creature);
        if (!Creature.HasPower<IntangiblePower>())
            await PowerCmd.Apply<IntangiblePower>(new ThrowingPlayerChoiceContext(), Creature, 99, Creature, null);
    }
#if STS2_0115
    public override Task AfterDeath(PlayerChoiceContext context, Creature creature, MegaCrit.Sts2.Core.Models.CardModel? cause, bool prevented, float seconds)
#else
    public override Task AfterDeath(PlayerChoiceContext context, Creature creature, bool prevented, float seconds)
#endif
    {
        if (creature != Creature || prevented || rewarded || !creature.IsEnemy ||
            creature.CombatState?.RunState is not { CurrentRoom: CombatRoom room } run) return Task.CompletedTask;
        rewarded = true;
        foreach (var player in run.Players) room.AddExtraReward(player, new GoldReward(20, 25, player));
        return Task.CompletedTask;
    }
}
