using static HBRGOSakiMod.Cards.ActionKind;
using static HBRGOSakiMod.Cards.Target;

namespace HBRGOSakiMod.Cards;

internal sealed partial class Resolution
{
    public void Single()
    {
        int hearts = input.Swordhearts - pay.Hearts;
        switch (spec.Id)
        {
            case Card.Strike: Hit(Value(6, 9)); break;
            case Card.Defend: Block(Value(5, 8)); break;
            case Card.ChihayaClassmate:
                if (input.Chosen != Form.Normal)
                {
                    Change(input.Chosen);
                    Do(DrawForm);
                }
                break;
            case Card.ChangeHands:
                Hit(Value(6, 9));
                if (input.Chosen != Form.Normal) Change(input.Chosen);
                break;
            case Card.GuardStance:
                Block(Value(6, 9));
                if (input.Chosen != Form.Normal) Change(input.Chosen);
                break;
            case Card.Breath: Swap(); Do(Weak, Value(1, 2), AnyEnemy); break;
            case Card.QuickSwitch: Swap(); Draw(Value(1, 2)); break;
            case Card.RestTime: Change(Form.Normal); Do(EnergyNextTurn, 2); break;
            case Card.Desuwa:
                Block(Value(8, 10));
                if (input.Roll > 75) Block(Value(8, 10));
                break;
            case Card.WholeNote: Block(Value(13, 17)); break;
            case Card.TrainingTime:
                Hit((decimal)Value(10, 13) + Bonus());
                if (input.IsCritical) Do(GrowCard, 6);
                break;
            case Card.Suburi:
                Hit(Value(4, 7));
                if (!input.MagicMode) Do(Swordheart);
                break;
            case Card.SightReading: Block(Value(5, 8)); Draw(Position.Current == Form.Normal ? 3 : 2); break;
            case Card.FingerRoll:
                for (int i = 0; i < X; i++)
                {
                    Swap();
                    if (Position.Current == Form.Normal) break;
                    Do(DamageUnpowered, 6, AllEnemies);
                }
                break;
            case Card.Transpose: Swap(); Draw(3); Buff(); break;
            case Card.ChargeStrike: Hit(Value(9, 12)); Do(Charge, Value(2, 3)); break;
            case Card.RapidCharge: Do(Charge, 4); Draw(Value(2, 3)); break;
            case Card.Cadence: Do(Charge, -input.Charge); Hit(Bonus()); break;
            case Card.Fudou: Block(Value(25, 33)); break;
            case Card.Fragile: Block(Value(7, 10)); break;
            case Card.Teleport:
                if (input.MagicMode) Do(Escape);
                Do(Swordheart, -hearts);
                for (int i = 0; i < hearts; i++) Block(Value(4, 6));
                if (input.MagicMode) Do(Charge, hearts / 2);
                break;
            case Card.Issen: Hit(Value(4, 6) * (input.MagicMode ? 2 : 1)); break;
            case Card.Momentum: Do(ExtraInitialDestruction, Value(25, 40), AnyEnemy); break;
            case Card.Karatake: Hit(Value(24, 30), power: 3); break;
            case Card.Marcato:
                Hit(Value(6, 9));
                Do(Vulnerable, 1, AnyEnemy);
                Do(Fragile, 1, AnyEnemy);
                break;
            case Card.Anticipation: Do(Energy, Value(1, 2)); Draw(1); break;
            case Card.Diligence: Do(Strength, Position.Attacks >= 3 ? 2 : 1); break;
            case Card.Meditation: Change(Form.Normal); Do(Swordheart, Value(1, 2)); Draw(1); break;
            case Card.Crescendo: Do(Charge, input.Charge); break;
            case Card.Fermata: Buff(); Draw(Value(2, 3)); break;
            case Card.ChargeBurst:
                Do(Charge, Value(1, 3));
                Hit(Bonus());
                break;
            case Card.Reverb:
                if (input.TargetBroken && !input.PermanentBreak) Do(ExtendBreak, 1, AnyEnemy);
                break;
            case Card.EatPassersby: Do(RemoveBlock, input.Block); Hit(Bonus()); break;
            case Card.Climax:
                if (input.TargetBroken) Do(DoubleDestruction, 1, AnyEnemy);
                break;
            case Card.Destiny: Do(Vulnerable, 3, AllEnemies); Do(Fragile, 2, AllEnemies); break;
            case Card.Arrangement: Do(UpgradeDeck); break;
            case Card.MagicSwordMode: Do(EnterMagicSword); break;
            case Card.Feint:
                Do(Evade);
                if (input.Multiplayer) Do(RedirectAllies);
                Draw(2);
                break;
            case Card.Anoko: Do(ActionKind.Buffer, 2); Do(StrongestShield); effects.Add(new AddMeditation(upgraded)); break;
            case Card.MagicSwordLuckySevenOpening:
                Do(OverdrivePercent, 50);
                Hit(input.AutomaticHits * Value(1, 2), dp: input.TargetVulnerableAndFragile ? 2 : 1);
                Do(Vulnerable, input.AutomaticHits, AnyEnemy);
                Do(Fragile, input.AutomaticHits, AnyEnemy);
                // The follow-up exists even at zero spent hearts. Its own relic hook can still add hits.
                effects.Add(new ActionEffect(TriggerLuckySeven, input.AutomaticHits));
                break;
            case Card.MagicSwordLuckySeven:
                Hit(Value(4, 7) + input.Powers.GetValueOrDefault(Card.Hokuto),
                    input.AutomaticHits, target: RandomEnemy);
                break;
            case Card.PerTurnCharge: Buff(Value(2, 3)); break;
            case Card.Improvisation or Card.Chiburi: Buff(2); break;
            case Card.Accent: Buff(8); break;
            case Card.Kiriotoshi: Buff(Value(3, 4)); break;
            case Card.MagicSwordEnhancement: Buff(Value(2, 3)); break;
            case Card.DoublePowers: Buff(100); break;
            case Card.MagicSwordSharing:
                if (!input.Has(Card.MagicSwordSharing)) Buff(77);
                break;
            case Card.Hokuto: Buff(3); break;
            case Card.Swift or Card.Unaccompanied or Card.MagicSwordUniversality
                or Card.SakuraRain or Card.Polyphony or Card.Fortissimo or Card.Cadenza or Card.Sostenuto
                or Card.SwordheartClarity or Card.Musou or Card.Symphony: Buff(); break;
            default: throw new InvalidOperationException($"No resolution for {spec.Id}");
        }
    }
}
