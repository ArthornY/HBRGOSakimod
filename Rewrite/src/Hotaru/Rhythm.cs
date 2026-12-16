using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using static HBRGOSakiMod.Hotaru.Move;

namespace HBRGOSakiMod.Hotaru;

public readonly record struct CounterRewards(int Draw, int Charge, int Energy, int Block, int RandomShots, int GiveRepeats);
public sealed class Rhythm
{
    private readonly Dictionary<(Move,string), int> abilities = [];
    private readonly HashSet<CardKind> types = [];
    private readonly HashSet<string> turnDebuffs = [];
    private readonly HashSet<(uint,string)> battleDebuffs = [];
    private readonly HashSet<Gun> habits = [], beats = [];
    private readonly List<(int Uses,int Block)> breathing = [];
    private int criticals, misses;
    private bool lucky, covered;
    private CardKind last;
    private int streak;
    private readonly Dictionary<CardKind, int> added = [];

    public int ManualPlays { get; private set; }
    public int SkillReduction { get; set; }
    public Dictionary<CardKind,int> Reductions { get; } = [];
    public int FirstBeatsGain { get; set; }
    public int RollPercent { get; set; }
    public int Echo { get; set; }
    public int Lingering { get; set; }
    public int Certain { get; set; }
    public int CannonPercent { get; set; }
    public int DamageOnly { get; set; }
    public int ActivationPercent { get; set; }
    public bool Targeted { get; set; }
    public int this[Move move, string variable = ""] => abilities.GetValueOrDefault((move, variable));
    public int Added(CardKind kind) => added.GetValueOrDefault(kind);

    public void Learn(Move move, bool plus)
    {
        var sheet = Library.ByMove[move];
        if (sheet.Kind != CardKind.Power) throw new ArgumentException("Expected a power.", nameof(move));
        abilities[(move,"")] = this[move] + 1;
        if (plus) abilities[(move,"+")] = this[move,"+"] + 1;
        foreach (var value in sheet.Values)
            abilities[(move,value.Name)] = this[move,value.Name] + value.Read(plus);
    }

    public void Reset()
    {
        types.Clear();
        turnDebuffs.Clear();
        habits.Clear();
        beats.Clear();
        breathing.Clear();
        Reductions.Clear();
        ManualPlays = criticals = misses = SkillReduction = FirstBeatsGain = RollPercent = Echo = 0;
        CannonPercent = ActivationPercent = DamageOnly = 0;
        Targeted = lucky = covered = false;
    }

    public int Reduction(CardKind kind, bool heldWarmth, int charge) =>
        Reductions.GetValueOrDefault(kind) + (heldWarmth && charge >= 3 ? 1 : 0) + (kind == CardKind.Skill ? SkillReduction : 0);

    public void Breathe(int times, int block) => breathing.Add((times,block));

    public int Habit(Gun g) => habits.Count < 2 && this[FingertipHabit] != 0 && habits.Add(g)
        ? this[FingertipHabit,"BaseGain"] : 0;

    public int Beat(Gun g) => FirstBeatsGain > 0 && beats.Add(g) ? FirstBeatsGain : 0;

    public int Cover()
    {
        if (covered || this[StillCovered] == 0) return 0;
        covered = true;
        return this[StillCovered,"Block"];
    }

    public (int Energy, int Charge, int Growth) Debuff(uint foe, string name, bool basic)
    {
        int energy = 0;
        if (turnDebuffs.Add(name))
        {
            energy = this[ConvergingFragments,"Energy"];
            if (basic) CannonPercent += this[IncompleteChord,"Percent"];
        }
        if (this[SixSenseRemnants] > 0 && battleDebuffs.Add((foe,name)))
            return (energy, this[SixSenseRemnants,"Charge"], this[SixSenseRemnants,"BaseGain"]);
        return (energy,0,0);
    }

    public CounterRewards Manual(CardKind kind, Die die, bool sacrificed, bool variableCost = false)
    {
        ManualPlays++;
        int draw = 0, charge = 0, energy = 0, block = 0, shots = 0, repeats = 0;
        if (kind is CardKind.Attack or CardKind.Skill or CardKind.Power && types.Add(kind))
        {
            draw += this[ThreeBreaths,"Cards"];
            charge += this[ThreeBreaths,"ChargePower"];
            if (types.Count == 3) shots = this[ThirdKnock,"Activations"];
        }
        if (die.Critical)
        {
            if (++criticals == 1) draw += this[BreathAfterMiss,"Cards"];
            if (criticals <= this[FarewellInertia,"CriticalLimit"]) repeats = this[FarewellInertia,"ExtraActions"];
        }
        else if (++misses <= this[BreathAfterMiss,"MissLimit"])
        {
            charge += this[BreathAfterMiss,"ChargePower"];
            block += this[BreathAfterMiss,"Block"];
        }
        if (!lucky && die.Score >= 91 && this[LuckyFavor] > 0)
        {
            lucky = true;
            energy += this[LuckyFavor,"Energy"];
        }
        if (kind == CardKind.Skill && !variableCost) SkillReduction = 0;
        if (kind == CardKind.Attack)
            for (int i = breathing.Count - 1; i >= 0; i--)
            {
                var status = breathing[i];
                block += status.Block;
                if (status.Uses <= 1) breathing.RemoveAt(i);
                else breathing[i] = (status.Uses-1, status.Block);
            }

        streak = kind == last ? streak + 1 : 1;
        last = kind;
        if (sacrificed && streak >= 2 && kind is CardKind.Attack or CardKind.Skill)
            added[kind] = Added(kind) + streak * this[MyHappiness,"BaseValueGain"];
        return new(draw,charge,energy,block,shots,repeats);
    }
}
