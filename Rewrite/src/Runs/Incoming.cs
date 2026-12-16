using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Senses;

namespace HBRGOSakiMod.Runs;

public sealed partial class Encounter
{
    private bool rain;
    private int enemyPhase;
    public int WeakTurns { get; private set; }
    public int VulnerableTurns { get; private set; }

    /// <summary>Advance every living enemy once, including those skipping their turn.</summary>
    public void BeginEnemyPhase()
    {
        if (!TurnEnded || enemyPhase == Round) return;
        enemyPhase = Round;
        for (int i = 0; i < enemies.Length; i++) enemies[i] = enemies[i].TickBreak();
    }

    private void EndEnemyPhase()
    {
        rain = false;
        foreach (var statuses in debuffs)
        {
            foreach (var id in new[] { ActionKind.Weak, ActionKind.Vulnerable, ActionKind.Fragile })
            {
                if (!statuses.TryGetValue(id, out int duration)) continue;
                if (duration > 1) statuses[id]--;
                else statuses.Remove(id);
            }
        }
    }

    /// <summary>Each invocation represents one attack command, possibly with many hits.
    /// The caller supplies intent damage after the attacker's own modifiers.</summary>
    public IReadOnlyList<HitResult> ReceiveAttack(int attacker, params Hit[] segments)
    {
        if ((uint)attacker >= enemies.Length) throw new ArgumentOutOfRangeException(nameof(attacker));
        if (Over || !enemies[attacker].IsAlive || segments.Length == 0) return [];
        if (segments.Any(hit => hit.Kind != HitKind.Attack))
            throw new ArgumentException("Only attack damage is eligible.", nameof(segments));

        bool feint = Evades > 0;
        bool owesHeart = false;
        if (feint)
        {
            Evades--;
            var strike = Play.RollAndPlan(Card.Strike, true, Snapshot(attacker) with { AutoPlay = true },
                dice, Round)!;
            History.Record(Deck.Definitions[Card.Strike].Key, strike.Roll);
            fighter.Stance = strike.Plan.After;
            ResolveEffects(strike.Plan, attacker, strike.Roll.Bonus, false);
            Drive = Drive.Credit(Overdrive.Meter.CardCharge(Overdrive.CardKind.Attack));
        }

        var results = new List<HitResult>();
        foreach (var original in segments)
        {
            if (!Hero.IsAlive || !enemies[attacker].IsAlive) break;
            var hit = rain ? original with { AttackPercent = original.AttackPercent - 50 } : original;
            if (ShieldCharges > 0)
            {
                var check = dice.Roll(new(Overdrive.CardKind.Other) { Round = Round, Use = RollUse.AdvantageOnly });
                History.Record("STRONGEST_SHIELD", check);
                hit = hit.WithStrongestShield(ShieldCharges, check.Best.Score);
            }
            decimal amount = hit.Preview(Hero);
            if (feint && !owesHeart && amount > 0)
            {
                // Equality spends the block and a heart. A strict surplus cancels the hit.
                if (hit.Route == HitRoute.Normal && amount < Hero.Block)
                {
                    results.Add(new(Hero, 0, 0, 0, 0));
                    continue;
                }
                owesHeart = true;
            }
            var impact = Hero.TakeHit(hit);
            if (impact.HpDamage > 0 && BufferCharges > 0)
            {
                BufferCharges--;
                var kept = impact.After.WithResources(Hero.Hp, impact.After.Dp, impact.After.Block,
                    impact.After.DpCeilingPercent);
                impact = impact with { After = kept, HpDamage = 0 };
            }
            Hero = impact.After;
            results.Add(impact);
            WeakTurns += impact.WeakApplied;
            VulnerableTurns += impact.VulnerableApplied;
            if (impact.ClearCharge) fighter.AddCharge(-Charge);
            if (impact.BlockSpent > 0 && impact.BlockSpent == impact.Damage && Power(Card.Kiriotoshi) > 0)
                Settle(attacker, enemies[attacker].TakeHit(new Hit(Power(Card.Kiriotoshi)) { Kind = HitKind.Fixed }));
        }
        if (owesHeart && Hearts >= HeartFactor)
        {
            SpendHearts(HeartFactor);
            if (MagicMode && Hearts == 0) FinishSword();
        }
        return results;
    }
}
