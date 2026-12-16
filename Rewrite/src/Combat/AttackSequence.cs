using HBRGOSakiMod.Cards;

namespace HBRGOSakiMod.Combat;

public readonly record struct StrikeResult(int TargetIndex, HitResult Result);

/// <summary>Repeated hits re-evaluate the defender after every hit. The number
/// of hits, in contrast, is frozen before the first segment of an attack.</summary>
public static class AttackSequence
{
    public static IEnumerable<StrikeResult> Resolve(Attack attack, IReadOnlyList<Combatant> targets,
        int selected, Func<int, int> randomIndex, Func<int, decimal, Hit> makeHit,
        bool extraBowDamage, bool brokenOnly = false, Func<int, Combatant>? refresh = null)
    {
        var current = targets.ToArray();
        bool Eligible(int i) => current[i].IsAlive && (!brokenOnly || current[i].BreakTurns > 0);
        int[] active = Enumerable.Range(0, current.Length).Where(Eligible).ToArray();
        if (active.Length == 0) yield break;

        StrikeResult Strike(int index, decimal share)
        {
            // A preceding hit may have triggered other effects, including a break bonus.
            var before = refresh?.Invoke(index) ?? current[index];
            var hit = makeHit(index, share);
            if (extraBowDamage && before.Dp > 0)
                hit = hit with { ExtraDpDamage = (hit with { Units = 1 }).Preview(before) };
            var result = before.TakeHit(hit);
            current[index] = result.After;
            return new(index, result);
        }

        IEnumerable<decimal> Segments(int index)
        {
            var unit = targets[index];
            int hits = attack.CountFor((int)Math.Min(int.MaxValue, unit.DestructionPercent), unit.BreakTurns > 0);
            for (int h = 0; h < hits; ++h) yield return 1m;
            foreach (decimal extra in attack.Additional) yield return extra;
        }

        if (attack.PerOpponent)
        {
            // Strong Shot fires separate volleys rather than a shared hit count.
            foreach (int i in active)
            foreach (decimal share in Segments(i))
            {
                if (!Eligible(i)) break;
                yield return Strike(i, share);
            }
            yield break;
        }

        if (attack.Target == Target.AnyEnemy && !active.Contains(selected)) yield break;
        int reference = active.Contains(selected) ? selected : active[0];
        foreach (decimal share in Segments(reference))
        {
            if (attack.Target == Target.AllEnemies)
            {
                foreach (int i in active)
                    if (Eligible(i)) yield return Strike(i, share);
            }
            else if (attack.Target == Target.RandomEnemy)
            {
                var live = active.Where(Eligible).ToArray();
                if (live.Length == 0) yield break;
                yield return Strike(live[randomIndex(live.Length)], share);
            }
            else
            {
                if (!Eligible(selected)) yield break;
                yield return Strike(selected, share);
            }
        }
    }
}
