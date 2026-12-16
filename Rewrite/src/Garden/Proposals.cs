namespace HBRGOSakiMod.Garden;

/// <summary>A promise belongs to one physical card. Its outstanding play can be
/// carried into the next encounter. Miya instead gains her bonus at battle end.</summary>
public static class ProposalRules
{
    public const int Pending = -1, WholeBattle = -2, Resolving = -3, Heart = 1;
    public static bool Eligible(Member member, int stage, int permanent) =>
        member is not (Member.Yuina or Member.Mari) && stage == 0 && permanent == 0;
    public static int Start(Member member) => member == Member.Miya ? WholeBattle : Pending;
    public static int Next(int stage) => stage switch
    {
        Resolving or Pending => Heart, WholeBattle => WholeBattle, _ => 0
    };
    public static int Extra(int stage, int permanent) => stage < 0 ? 0 : stage == Heart || permanent > 0 ? 1 : 0;
    public static (int San, int Popularity, int Next, bool Vote) Advance(int kinds, int san, int roll,
        int popularity, int round)
    {
        int after = Math.Max(0, san - Math.Clamp(roll, 1, 100));
        int gained = (int)Math.Min(int.MaxValue, 1L + popularity);
        if (kinds < 4 || gained < 10) return (after, gained, round, false);
        int start = Math.Clamp(round, 0, 8) + 1;
        return (after, start, start, true);
    }
}
