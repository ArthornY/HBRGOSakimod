namespace HBRGOSakiMod.World;

public sealed class BossCycle
{
    public bool Warped { get; private set; }
    public bool Pending { get; private set; }
    public int CheckIn { get; private set; } = 3;
    private int actions;
    private bool spear;

    public void Warp()
    {
        if (Warped) return;
        Warped = true;
        actions = 0;
    }

    public string? ForcedMove(string id, bool armored) => id switch
    {
        "DIAMOND_EYEBALL" when armored && Pending => "DIVIDE_EXPLOSION",
        "DIAMOND_EYEBALL" when armored && CheckIn == 1 => "DP_REMAINING_CHECK",
        "FLAT_HAND" when Warped && actions >= 3 && !spear => "DEATH_SPEAR",
        _ => null
    };
    public void Break() => Pending = false;
    public void Complete(string move)
    {
        Pending = move == "DP_REMAINING_CHECK";
        CheckIn = CheckIn == 1 ? 4 : CheckIn - 1;
        if (Warped) actions++;
        if (move == "DEATH_SPEAR") spear = true;
    }
    public bool Accepts(bool? critical, decimal value) => !Warped || (critical ?? value >= 40);
}
