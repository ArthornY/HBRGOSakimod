using static HBRGOSakiMod.Cards.ActionKind;
using static HBRGOSakiMod.Cards.Target;

namespace HBRGOSakiMod.Cards;

internal sealed partial class Resolution
{
    public void Face(Form face, bool second)
    {
        bool dual = face == Form.Dual;
        int Pair(int dualBase, int dualPlus, int bowBase, int bowPlus) =>
            dual ? Value(dualBase, dualPlus) : Value(bowBase, bowPlus);
        void Split(int d, int du, int b, int bu, int blades = 1, int arrows = 1) =>
            Hit(Pair(d, du, b, bu), dual ? blades : arrows);
        switch (spec.Id)
        {
            case Card.StrongBeat: Split(4, 6, 7, 10, 2); break;
            case Card.SwallowReversal: Split(3, 4, 5, 7, 2); break;
            case Card.NextTurnEnergyStrike:
                Split(8, 11, 7, 10);
                if (dual) Draw(pay.Chase ? 2 : 1);
                else Do(DrawIfDpBreak);
                break;
            case Card.FragileDoubleStrike: Hit(Value(4, 5), dual ? 3 : 2, 3); break;
            case Card.ArmorPierce: Hit(Pair(4, 5, 6, 8), dual ? 2 : 1, dp: 2); break;
            case Card.Counterpoint:
                Split(5, 7, 4, 6);
                Block(Value(5, 7));
                break;
            case Card.Diminuendo:
                Block(Pair(5, 8, 6, 9));
                Do(Weak, dual ? 2 : 1, dual ? AnyEnemy : AllEnemies);
                break;
            case Card.Pizzicato:
                Split(4, 6, 2, 3, 1, 2);
                if (dual && pay.Chase && !input.ReturnedThisTurn) Do(ReturnToHand);
                break;
            case Card.Staccato:
                Split(5, 8, 6, 9);
                Do(dual ? Vulnerable : Fragile, 1, AnyEnemy);
                break;
            case Card.Legato: Hit(Value(6, 8), 2); break;
            case Card.Tuning:
                if (!second) Draw(Value(2, 3));
                Buff(face: face);
                break;
            case Card.RollBoostStrike:
                Hit(8m + Bonus(face), perBreak: dual ? 0 : Value(4, 6));
                break;
            case Card.BladeDance:
            case Card.Duet: Buff(face: face); break;
            case Card.AnswerPhrase: Split(8, 11, 5, 7); break;
            case Card.SniperMode:
                Hit(Pair(7, 9, 11, 14) * (dual && input.Stance.Attacks == 0 ? 2 : 1), fixedTarget: true);
                break;
            case Card.Chord: Split(5, 7, 9, 12, 2); break;
            case Card.OverclockUpgrade:
                Hit(Pair(8, 11, 7, 9), 2, Position.Current == Form.Bow && Position.Switches > 0 ? 3 : 1);
                break;
            case Card.Arpeggio: Hit(dual ? 6 : 5, X); break;
            case Card.Tutti: Split(8, 10, 20, 25, 3); break;
            case Card.Sforzando:
                Do(Vulnerable, Pair(2, 3, 1, 2), dual ? AnyEnemy : AllEnemies);
                if (!dual) Do(Fragile, Value(1, 2), AllEnemies);
                break;
            case Card.Collapse: Do(LoseDp, (dual ? 3 : 2) * input.Block, dual ? AnyEnemy : AllEnemies); break;
            case Card.Accompaniment:
            case Card.DualSwordsEnhancement:
                if (!second) Buff();
                break;
            case Card.SwitchingSlash:
                Hit(Pair(4, 5, 3, 4), 3 + CardScaling.ExtraHits(face, input), bowVolley: !dual);
                break;
            case Card.StrongShot:
                Hit(Value(4, 5), 3, 2, target: AnyEnemy, fixedTarget: true, scaling: dual ? 2 : 1, perEnemy: !dual);
                break;
            case Card.Ritardando:
                Hit((decimal)Pair(6, 8, 12, 16) + Bonus(face), dual ? 2 : 1);
                break;
            case Card.Retrograde:
                if (dual) Hit(Value(9, 12), 2, target: AllEnemies);
                else Hit(Value(4, 5), 4, fixedTarget: true);
                break;
            case Card.Finale: Split(7, 9, 16, 21, 3); break;
            default: throw new InvalidOperationException($"No form resolution for {spec.Id}");
        }
    }
}
