namespace HBRGOSakiMod.Cards;

/// <summary>Only visible counters enter a preview. A committed play supplies its
/// post-chase stance and actual charge gain after the dice have been rolled.</summary>
public static class CardScaling
{
    public static bool Applies(Form face, Situation state) =>
        face == Form.Normal || state.Stance.Current == Form.Normal || state.Stance.Current == face ||
        state.Has(Card.Polyphony);

    public static int ExtraHits(Form face, Situation state) => face switch
    {
        Form.Dual => Math.Max(0, state.Stance.Chases),
        Form.Bow => Math.Max(0, state.Broken),
        _ => 0
    };

    public static int Bonus(Card id, Form face, bool upgraded, Situation state, Stance? committed = null)
    {
        var counters = committed ?? state.Stance;
        long value = id switch
        {
            Card.RollBoostStrike when face == Form.Dual => (upgraded ? 3L : 2L) * counters.TotalChases,
            Card.RollBoostStrike when face == Form.Bow => (upgraded ? 6L : 4L) * counters.Breaks,
            Card.Ritardando => face == Form.Dual ? state.DualGrowth : state.BowGrowth,
            Card.Cadence => state.Charge * 3L,
            Card.ChargeBurst => state.ChargeAfterGain ?? state.Charge + (upgraded ? 3L : 1L),
            Card.EatPassersby => state.Block * 2L,
            Card.TrainingTime => state.Growth,
            _ => 0L
        };
        return (int)Math.Clamp(value, 0, int.MaxValue);
    }
}
