using HBRGOSakiMod.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;

namespace HBRGOSakiMod.Runtime;

internal static class CardDisplay
{
    internal static string Portrait(Definition spec, Form current) =>
        ImageHelper.GetImagePath("packed/card_portraits/hbrgo_saki/" + Presentation.Portraits.Face(spec, current));

    internal static IEnumerable<DynamicVar> Vars(Definition spec)
    {
        foreach (var (name, value) in Values(spec, false))
        {
            yield return name switch
            {
                "DualDamage" => new CounterDamage(name, value, Form.Dual),
                "BowDamage" => new CounterDamage(name, value, Form.Bow),
                "Damage" when spec.Id is Card.ChargeBurst or Card.Cadence or Card.EatPassersby
                    or Card.TrainingTime => new CounterDamage(name, value, Form.Normal),
                "DualBlock" => new StanceBlock(name, value, Form.Dual),
                "BowBlock" => new StanceBlock(name, value, Form.Bow),
                "DualHits" or "BowHits" when spec.Id == Card.SwitchingSlash =>
                    new PriorHits(name, value, name == "DualHits" ? Form.Dual : Form.Bow),
                "Energy" => new EnergyVar(value),
                "Cards" => new CardsVar(value),
                "Block" => new BlockVar(value, MegaCrit.Sts2.Core.ValueProps.ValueProp.Move),
                "Damage" => new DamageVar(value, MegaCrit.Sts2.Core.ValueProps.ValueProp.Move),
                _ => new IntVar(name, value)
            };
        }
    }

    internal static void Upgrade(Definition spec, DynamicVarSet variables)
    {
        var baseline = Values(spec, false);
        foreach (var (key, improved) in Values(spec, true))
        {
            int change = improved - baseline[key];
            if (change != 0) variables[key].UpgradeValueBy(change);
        }
    }

    // Generate static description values from a deterministic, unmodified preview.
    // Context-dependent counters start at zero and do not consume a real player's RNG.
    internal static Dictionary<string, int> Values(Definition spec, bool upgraded)
    {
        Dictionary<string, int> values = new(StringComparer.Ordinal);
        var id = spec.Id;
        void Preview(Form form, string prefix)
        {
            var setup = new Situation(new Stance(form, NextChases: id == Card.AnswerPhrase, Attacks: 1), 3)
            {
                AttackIncoming = true, AutoPlay = spec.Finisher, AutomaticHits = 1,
                Swordhearts = 1, MagicMode = id == Card.Feint, Chosen = Form.Bow,
                IsCritical = id == Card.TrainingTime, TargetBroken = true,
                Broken = id is Card.AnswerPhrase or Card.Climax ? 1 : 0
            };
            var plan = Play.Plan(id, upgraded, setup) ?? throw new InvalidOperationException(spec.Key);
            foreach (var effect in plan.Effects)
            {
                if (effect is Attack attack)
                {
                    values[prefix + "Damage"] = (int)attack.Amount;
                    if (attack.Hits > 1) values[prefix + "Hits"] = attack.Hits;
                }
                if (effect is not ActionEffect action || action.Amount <= 0) continue;
                string? key = action.Kind switch
                {
                    ActionKind.Block => prefix + "Block",
                    ActionKind.Draw => "Cards",
                    ActionKind.Charge => "ChargePower",
                    ActionKind.Swordheart => "SwordheartPower",
                    ActionKind.Energy or ActionKind.EnergyNextTurn => "Energy",
                    ActionKind.Weak => prefix.Length == 0 ? "WeakPower" : prefix + "Weak",
                    ActionKind.Strength => "StrengthPower",
                    ActionKind.Vulnerable when id == Card.Sforzando => form == Form.Dual ? "DualVulnerable" : "BowDebuff",
                    ActionKind.Vulnerable => "VulnerablePower",
                    ActionKind.Fragile => "FragilePower",
                    ActionKind.ExtraInitialDestruction => "MomentumMarkPower",
                    ActionKind.ExtendBreak => "Turns",
                    ActionKind.DamageUnpowered => "Damage",
                    ActionKind.Buffer => "BufferPower",
                    ActionKind.StrongestShield => "StrongestShieldPower",
                    ActionKind.OverdrivePercent => "Overclock",
                    ActionKind.GrowCard => "Growth",
                    _ => null
                };
                if (key != null) values[key] = action.Amount;
            }
            if (plan.Effects.OfType<Status>().FirstOrDefault() is { } buff)
            {
                string? key = id switch
                {
                    Card.Accent => "BlockPerCritical",
                    Card.Chiburi => "SwordheartPower",
                    Card.Improvisation => "Cards",
                    Card.Kiriotoshi => "RetaliateDamage",
                    Card.MagicSwordEnhancement => "HpDamage",
                    Card.PerTurnCharge => "ChargePower",
                    Card.DoublePowers => "CapIncrease",
                    Card.Hokuto => "DamagePerHit",
                    Card.Symphony or Card.MagicSwordUniversality => "Energy",
                    _ => null
                };
                if (key != null) values[key] = buff.Amount;
            }
        }

        Preview(Form.Dual, spec.UsesForm ? "Dual" : "");
        if (spec.UsesForm) Preview(Form.Bow, "Bow");
        switch (id)
        {
            case Card.Accompaniment: values["ChaseBlock"] = 2; values["BreakBlock"] = 8; break;
            case Card.Cadence: values["DamagePerCharge"] = 3; values["Damage"] = 0; break;
            case Card.Chord: values["ExtraDice"] = spec.ExtraDice; break;
            case Card.Collapse: values["DualTimes"] = 3; values["BowTimes"] = 2; break;
            case Card.Diligence: values["Attacks"] = 3; break;
            case Card.MagicSwordSharing: values["Cards"] = 1; values["RollBonus"] = 77; break;
            case Card.OverclockUpgrade: values["BreakBonus"] = 2; break;
            case Card.RollBoostStrike:
                values["DualGrowth"] = upgraded ? 3 : 2;
                values["BowGrowth"] = upgraded ? 6 : 4;
                break;
            case Card.Teleport: values["SwordheartPerCharge"] = 2; break;
            case Card.ChargeBurst: values["DamagePerCharge"] = 1; values["Damage"] = 0; break;
            case Card.EatPassersby: values["Times"] = 2; values["Damage"] = 0; break;
            case Card.Ritardando: values["DualGrowth"] = 2; values["BowGrowth"] = 4; break;
            case Card.StrongShot: values["BaseHits"] = values["DualHits"]; break;
            case Card.MagicSwordLuckySevenOpening: values["PerSwordheart"] = values["Damage"]; break;
        }
        return values;
    }
}
